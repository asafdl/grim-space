using GrimSpace.Battle.Objectives;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem.Ids;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Run.Items;

public sealed class Inventory
{
	public const int MaxStashCores = 100;
	private readonly Dictionary<string, ItemEntry> _entries = new(StringComparer.Ordinal);

	public IReadOnlyCollection<ShipInstance> All =>
		AllItems.OfType<ShipInstance>().ToArray();

	public IReadOnlyCollection<IItem> RootItems =>
		_entries.Values.Select(entry => entry.Item).ToArray();

	public IReadOnlyCollection<IItem> AllItems =>
		_entries.Values.SelectMany(entry => EnumerateItems(entry.Item)).ToArray();

	internal Inventory CloneForFork()
	{
		var clone = new Inventory();
		foreach (var (id, entry) in _entries)
			clone._entries.Add(id, new ItemEntry(entry.Item.Clone(), entry.OwnerId));
		return clone;
	}

	internal IReadOnlyList<InventorySnapshotEntry> CaptureSnapshot() =>
		_entries.Values
			.Select(entry => new InventorySnapshotEntry(CloneItem(entry.Item), entry.OwnerId))
			.ToArray();

	internal void RestoreSnapshot(IEnumerable<InventorySnapshotEntry> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);
		_entries.Clear();
		foreach (var entry in entries)
			Register(entry.Item, entry.OwnerId);
	}

	public void Register(IItem item, string ownerId)
	{
		ArgumentNullException.ThrowIfNull(item);
		ArgumentException.ThrowIfNullOrEmpty(ownerId);
		if (TryGetItem(item.Id, out var existing))
		{
			if (existing is not ShipInstance existingShip
				|| item is not ShipInstance ship
				|| existingShip.Spec.Chassis != ship.Spec.Chassis)
			{
				if (existing is CoreItem existingCore && item is CoreItem core && existingCore.Matches(core)
					&& IsOwnedBy(item.Id, ownerId))
					return;
				throw new InvalidOperationException($"Inventory item '{item.Id}' is already registered.");
			}

			if (!IsOwnedBy(item.Id, ownerId))
				throw new InvalidOperationException(
					$"Item '{item.Id}' is already registered to another owner.");
			return;
		}

		EnsureUniqueItemIds(item);
		if (item is CoreItem && StashCoresOwnedBy(ownerId).Count >= MaxStashCores)
			throw new InvalidOperationException($"Fleet '{ownerId}' has reached the {MaxStashCores}-core stash limit.");
		_entries[item.Id] = new ItemEntry(item, ownerId);
	}

	public IReadOnlyList<CoreItem> StashCoresOwnedBy(string ownerId) =>
		_entries.Values.Where(entry => entry.OwnerId == ownerId)
			.Select(entry => entry.Item).OfType<CoreItem>().ToArray();

	public bool CanInstallCore(string coreId, string shipId, CoreSlot slot, string? expectedCoreId = null)
	{
		if (!_entries.TryGetValue(coreId, out var source) || source.Item is not CoreItem core
			|| !_entries.TryGetValue(shipId, out var target) || target.Item is not ShipInstance ship
			|| source.OwnerId != target.OwnerId
			|| !ShipInstance.CoreFitsSlot(ship.Spec, slot, core))
			return false;
		var occupyingId = ship.MountedCores.TryGetValue(slot, out var occupying) ? occupying.Id : null;
		return occupyingId == expectedCoreId;
	}

	public static int ScrapAlloyFor(CoreItem core) => checked(30 * core.Tier);

	public static ResourceBundle ScrapYieldFor(CoreItem core) =>
		ResourceBundle.Create(
			(ResourceId.ScrapAlloy, ScrapAlloyFor(core)),
			(ResourceId.IndustrialCore, core.Tier == 4 ? 1 : 0));

	public static ResourceBundle ScrapYieldFor(IEnumerable<CoreItem> cores)
	{
		ArgumentNullException.ThrowIfNull(cores);
		var alloy = 0;
		var industrialCores = 0;
		foreach (var core in cores)
		{
			alloy = checked(alloy + ScrapAlloyFor(core));
			if (core.Tier == 4)
				industrialCores++;
		}

		return ResourceBundle.Create(
			(ResourceId.ScrapAlloy, alloy),
			(ResourceId.IndustrialCore, industrialCores));
	}

	public void Register(ShipInstance ship, string ownerId) => Register((IItem)ship, ownerId);

	public void Update(ShipInstance ship)
	{
		ArgumentNullException.ThrowIfNull(ship);
		if (!_entries.TryGetValue(ship.Id, out var entry) || entry.Item is not ShipInstance current)
			throw new KeyNotFoundException($"Ship '{ship.Id}' is not registered at the inventory root.");

		if (!CoresMatch(current, ship))
			throw new InvalidOperationException("Ship updates cannot change installed cores.");
		EnsureUniqueItemIds(ship, ship.Id);
		_entries[ship.Id] = new ItemEntry(ship, entry.OwnerId);
	}

	public void EquipCore(string coreId, string shipId, CoreSlot slot)
	{
		ArgumentException.ThrowIfNullOrEmpty(coreId);
		ArgumentException.ThrowIfNullOrEmpty(shipId);
		var source = FindCoreLocation(coreId);
		if (!_entries.TryGetValue(shipId, out var targetEntry) || targetEntry.Item is not ShipInstance targetShip)
			throw new KeyNotFoundException($"Ship '{shipId}' is not registered at the inventory root.");
		if (!string.Equals(source.OwnerId, targetEntry.OwnerId, StringComparison.Ordinal))
			throw new InvalidOperationException(
				$"Core '{coreId}' and ship '{shipId}' are owned by different fleets.");
		if (targetShip.MountedCores.TryGetValue(slot, out var occupyingCore)
			&& !string.Equals(occupyingCore.Id, coreId, StringComparison.Ordinal))
			throw new InvalidOperationException($"Core slot '{slot}' on ship '{shipId}' is already occupied.");

		if (source.ParentShip is { } parent)
		{
			if (parent.Id == targetShip.Id && source.Slot == slot)
				return;
			throw new InvalidOperationException($"Installed core '{coreId}' cannot be moved.");
		}

		var targetAfter = targetShip.WithCoreAtSlot(slot, source.Core);
		_entries.Remove(coreId);
		_entries[targetAfter.Id] = new ItemEntry(targetAfter, targetEntry.OwnerId);
	}

	public void ReplaceCore(string coreId, string shipId, CoreSlot slot, string expectedCoreId)
	{
		ArgumentException.ThrowIfNullOrEmpty(coreId);
		ArgumentException.ThrowIfNullOrEmpty(shipId);
		ArgumentException.ThrowIfNullOrEmpty(expectedCoreId);
		var source = FindCoreLocation(coreId);
		if (source.ParentShip is not null)
			throw new InvalidOperationException($"Installed core '{coreId}' cannot be moved.");
		if (!_entries.TryGetValue(shipId, out var targetEntry) || targetEntry.Item is not ShipInstance targetShip)
			throw new KeyNotFoundException($"Ship '{shipId}' is not registered at the inventory root.");
		if (!string.Equals(source.OwnerId, targetEntry.OwnerId, StringComparison.Ordinal))
			throw new InvalidOperationException(
				$"Core '{coreId}' and ship '{shipId}' are owned by different fleets.");
		if (!targetShip.MountedCores.TryGetValue(slot, out var occupyingCore)
			|| !string.Equals(occupyingCore.Id, expectedCoreId, StringComparison.Ordinal))
			throw new InvalidOperationException($"Core slot '{slot}' on ship '{shipId}' has changed.");

		var targetAfter = targetShip.WithCoreAtSlot(slot, source.Core);
		_entries.Remove(coreId);
		_entries[targetAfter.Id] = new ItemEntry(targetAfter, targetEntry.OwnerId);
	}

	public void UnequipCore(string coreId)
	{
		ArgumentException.ThrowIfNullOrEmpty(coreId);
		var source = FindCoreLocation(coreId);
		if (source.ParentShip is not null)
			throw new InvalidOperationException($"Installed core '{coreId}' cannot be unequipped.");
	}

	public void Remove(string itemId)
	{
		ArgumentException.ThrowIfNullOrEmpty(itemId);
		if (_entries.Remove(itemId))
			return;

		foreach (var entry in _entries.Values)
		{
			if (entry.Item is not ShipInstance ship)
				continue;

			var slot = ship.MountedCores.Keys.FirstOrDefault(candidate =>
				ship.MountedCores[candidate].Id == itemId);
			if (!ship.MountedCores.TryGetValue(slot, out var core)
				|| !string.Equals(core.Id, itemId, StringComparison.Ordinal))
				continue;

			throw new InvalidOperationException($"Installed core '{itemId}' can only be destroyed by replacement.");
		}

		throw new KeyNotFoundException($"Inventory item '{itemId}' is not registered.");
	}

	public void Register(ShipSpawnDeclaration declaration, string ownerId)
	{
		ArgumentNullException.ThrowIfNull(declaration);
		ArgumentException.ThrowIfNullOrEmpty(ownerId);
		var loadout = string.Equals(ownerId, StarSystemActorIds.PlayerFleet, StringComparison.Ordinal)
			? ShipCatalog.NewRunLoadoutFor(declaration.Chassis)
			: ShipCatalog.LoadoutForTier(declaration.Chassis, declaration.GearTier, declaration.RollSeed);
		Register(
			ShipInstance.FromSpec(declaration.ShipId, ShipCatalog.SpecFor(declaration.Chassis), loadout),
			ownerId);
	}

	public bool TryGetOwnerId(string itemId, out string ownerId)
	{
		ArgumentException.ThrowIfNullOrEmpty(itemId);
		foreach (var entry in _entries.Values)
		{
			if (EnumerateItems(entry.Item).Any(item => string.Equals(item.Id, itemId, StringComparison.Ordinal)))
			{
				ownerId = entry.OwnerId;
				return true;
			}
		}

		ownerId = string.Empty;
		return false;
	}

	public bool IsOwnedBy(string itemId, string ownerId)
	{
		ArgumentException.ThrowIfNullOrEmpty(ownerId);
		return TryGetOwnerId(itemId, out var current)
			&& string.Equals(current, ownerId, StringComparison.Ordinal);
	}

	public bool IsPlayerOwned(string itemId) =>
		IsOwnedBy(itemId, StarSystemActorIds.PlayerFleet);

	public IReadOnlyList<ShipInstance> ShipsOwnedBy(string ownerId)
	{
		ArgumentException.ThrowIfNullOrEmpty(ownerId);
		return _entries.Values
			.Where(entry => string.Equals(entry.OwnerId, ownerId, StringComparison.Ordinal))
			.SelectMany(entry => EnumerateItems(entry.Item))
			.OfType<ShipInstance>()
			.ToArray();
	}

	public IReadOnlyList<IItem> ItemsOwnedBy(string ownerId)
	{
		ArgumentException.ThrowIfNullOrEmpty(ownerId);
		return _entries.Values
			.Where(entry => string.Equals(entry.OwnerId, ownerId, StringComparison.Ordinal))
			.SelectMany(entry => EnumerateItems(entry.Item))
			.ToArray();
	}

	public ShipInstance Get(string shipId) =>
		TryGet(shipId, out var ship)
			? ship
			: throw new KeyNotFoundException($"Ship '{shipId}' is not registered.");

	public bool TryGet(string shipId, out ShipInstance ship)
	{
		if (_entries.TryGetValue(shipId, out var entry) && entry.Item is ShipInstance found)
		{
			ship = found;
			return true;
		}

		ship = null!;
		return false;
	}

	public IItem GetItem(string itemId) =>
		TryGetItem(itemId, out var item)
			? item
			: throw new KeyNotFoundException($"Inventory item '{itemId}' is not registered.");

	public bool TryGetItem(string itemId, out IItem item)
	{
		ArgumentException.ThrowIfNullOrEmpty(itemId);
		foreach (var entry in _entries.Values)
		{
			var found = EnumerateItems(entry.Item)
				.FirstOrDefault(candidate => string.Equals(candidate.Id, itemId, StringComparison.Ordinal));
			if (found is null)
				continue;

			item = found;
			return true;
		}

		item = null!;
		return false;
	}

	public bool Matches(string shipId, ShipInstance expected)
	{
		ArgumentNullException.ThrowIfNull(expected);
		if (!TryGet(shipId, out var current))
			return false;

		return string.Equals(current.Id, expected.Id, StringComparison.Ordinal)
			&& current.CurrentHullPoints == expected.CurrentHullPoints
			&& current.CurrentShieldPoints.Matches(expected.CurrentShieldPoints)
			&& LoadoutMatches(current, expected)
			&& CoresMatch(current, expected);
	}

	private static bool LoadoutMatches(ShipInstance current, ShipInstance before) =>
		current.Spec.Chassis == before.Spec.Chassis
		&& current.Loadout.BaseHullPoints == before.Loadout.BaseHullPoints
		&& current.Loadout.HullUpgradeTier == before.Loadout.HullUpgradeTier
		&& current.Loadout.ShieldUpgradeTiers.Matches(before.Loadout.ShieldUpgradeTiers)
		&& current.Loadout.BaseShieldPoints.Matches(before.Loadout.BaseShieldPoints)
		&& current.Loadout.InstalledAbilities.SequenceEqual(before.Loadout.InstalledAbilities)
		&& current.Loadout.Buffs.SequenceEqual(before.Loadout.Buffs)
		&& current.Loadout.WeaponDamagePercent == before.Loadout.WeaponDamagePercent
		&& current.Loadout.OverdriveDamageBonusPercent == before.Loadout.OverdriveDamageBonusPercent;

	private static bool CoresMatch(ShipInstance current, ShipInstance expected) =>
		current.MountedCores.Count == expected.MountedCores.Count
		&& current.MountedCores.All(pair =>
			expected.MountedCores.TryGetValue(pair.Key, out var core)
			&& pair.Value.Matches(core));

	public void ApplyHandoff(UnitStateHandoff handoff)
	{
		var ship = Get(handoff.Id);
		if (ship.Spec.Chassis != handoff.Chassis)
			throw new InvalidOperationException(
				$"Handoff chassis '{handoff.Chassis}' does not match registry chassis '{ship.Spec.Chassis}' for ship '{handoff.Id}'.");

		ship.CurrentHullPoints = handoff.CurrentHullPoints;
		ship.CurrentShieldPoints = handoff.CurrentShieldPoints.Clone();
	}

	private static IItem CloneItem(IItem item) => item.Clone();

	private static IEnumerable<IItem> EnumerateItems(IItem root)
	{
		yield return root;
		if (root is not ShipInstance ship)
			yield break;

		foreach (var core in ship.MountedCores.Values)
			yield return core;
	}

	private CoreLocation FindCoreLocation(string coreId)
	{
		if (_entries.TryGetValue(coreId, out var rootEntry))
		{
			if (rootEntry.Item is CoreItem rootCore)
				return new CoreLocation(rootCore, rootEntry.OwnerId, null, null);

			throw new InvalidOperationException($"Inventory item '{coreId}' is not a core.");
		}

		foreach (var entry in _entries.Values)
		{
			if (entry.Item is not ShipInstance ship)
				continue;

			foreach (var (slot, core) in ship.MountedCores)
			{
				if (string.Equals(core.Id, coreId, StringComparison.Ordinal))
					return new CoreLocation(core, entry.OwnerId, ship, slot);
			}
		}

		throw new KeyNotFoundException($"Core '{coreId}' is not registered.");
	}

	private void EnsureUniqueItemIds(IItem root, string? excludingRootId = null)
	{
		var ids = EnumerateItems(root).Select(item => item.Id).ToArray();
		if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
			throw new InvalidOperationException($"Inventory item tree rooted at '{root.Id}' contains duplicate IDs.");

		var existingIds = _entries.Values
			.Where(entry => !string.Equals(entry.Item.Id, excludingRootId, StringComparison.Ordinal))
			.SelectMany(entry => EnumerateItems(entry.Item))
			.Select(item => item.Id)
			.ToHashSet(StringComparer.Ordinal);
		var duplicate = ids.FirstOrDefault(existingIds.Contains);
		if (duplicate is not null)
			throw new InvalidOperationException($"Inventory item ID '{duplicate}' is already registered.");
	}

	private readonly record struct CoreLocation(
		CoreItem Core,
		string OwnerId,
		ShipInstance? ParentShip,
		CoreSlot? Slot);
}

internal readonly record struct InventorySnapshotEntry(IItem Item, string OwnerId);
