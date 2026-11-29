using System.Collections.ObjectModel;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;
using GrimSpace.Units.Specs;

namespace GrimSpace.Units;

public sealed class ShipInstance : IItem
{
	private readonly Dictionary<CoreSlot, CoreItem> _mountedCores;
	private readonly IReadOnlyDictionary<CoreSlot, CoreItem> _mountedCoresView;

	public string Id { get; }
	public ShipSpec Spec { get; }
	public ShipLoadout Loadout { get; set; }
	public int CurrentHullPoints { get; set; }
	public FaceShieldPoints CurrentShieldPoints { get; set; }
	public IReadOnlyDictionary<CoreSlot, CoreItem> MountedCores => _mountedCoresView;

	public ShipInstance(
		string id,
		ShipSpec spec,
		ShipLoadout loadout,
		int currentHullPoints,
		FaceShieldPoints currentShieldPoints,
		IEnumerable<KeyValuePair<CoreSlot, CoreItem>>? mountedCores = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(id);
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(loadout);
		ArgumentNullException.ThrowIfNull(currentShieldPoints);
		ShipLoadout.EnsureCompatibleWith(spec, loadout);
		Id = id;
		Spec = spec;
		Loadout = loadout;
		CurrentHullPoints = currentHullPoints;
		CurrentShieldPoints = currentShieldPoints;
		_mountedCores = [];
		_mountedCoresView = new ReadOnlyDictionary<CoreSlot, CoreItem>(_mountedCores);
		if (mountedCores is null)
			return;

		foreach (var (slot, core) in mountedCores)
		{
			ArgumentNullException.ThrowIfNull(core);
			EnsureCoreFitsSlot(spec, slot, core);
			if (core.Id == Id || _mountedCores.Values.Any(existing => existing.Id == core.Id))
				throw new ArgumentException($"Ship '{Id}' contains duplicate item ID '{core.Id}'.", nameof(mountedCores));
			if (!_mountedCores.TryAdd(slot, core.Clone()))
				throw new ArgumentException($"Ship '{Id}' has more than one core in slot '{slot}'.", nameof(mountedCores));
		}
	}

	public static ShipInstance FromCatalog(string id, EType chassis) =>
		ShipInstance.FromSpec(id, ShipCatalog.SpecFor(chassis), ShipCatalog.LoadoutForTier(chassis, EShipGearTier.T0));

	public static ShipInstance FromSpec(string id, ShipSpec spec, ShipLoadout loadout) =>
		new(id, spec, loadout, loadout.BaseHullPoints, loadout.BaseShieldPoints.Clone());

	public ShipInstance Clone() =>
		new(
			Id,
			Spec,
			Loadout.DeepCopy(),
			CurrentHullPoints,
			CurrentShieldPoints.Clone(),
			_mountedCores);

	IItem IItem.Clone() => Clone();

	internal ShipInstance WithCoreAtSlot(CoreSlot slot, CoreItem? core)
	{
		var updated = new Dictionary<CoreSlot, CoreItem>(_mountedCores);
		if (core is null)
			updated.Remove(slot);
		else
		{
			EnsureCoreFitsSlot(Spec, slot, core);
			updated[slot] = core;
		}

		return new ShipInstance(
			Id,
			Spec,
			Loadout.DeepCopy(),
			CurrentHullPoints,
			CurrentShieldPoints.Clone(),
			updated);
	}

	public ShipCombatConfiguration CreateCombatConfiguration()
	{
		var installed = Loadout.InstalledAbilities.ToDictionary(ability => ability.Mount);
		var shieldFlatPoints = 0;
		var shieldPercent = new PercentStack();
		var hullFlatPoints = 0;
		var hullPercent = new PercentStack();
		var heatCapacityPercent = new PercentStack();
		var heatRecoveryPercent = new PercentStack();
		var overdriveDamagePercent = new PercentStack();
		var weaponDamageModifiers = new List<CoreModifier>();
		var heatModifiers = new List<CoreModifier>();
		var globalHeat = new PercentStack();
		var movementHeat = new PercentStack();
		var maneuverHeat = new PercentStack();
		var actionPoints = 0;
		var maneuverPoints = 0;
		var initiative = 0;
		var shieldRegeneration = Spec.ShieldRegenerationPerTurn;

		foreach (var (slot, core) in _mountedCores)
		{
			if (core.Kind == ECoreKind.Weapon)
			{
				var kind = slot.AbilityKind
					?? throw new InvalidOperationException($"Weapon core '{core.Id}' has no target ability.");
				var matchingAbilities = installed.Values.Where(ability => ability.Kind == kind).ToArray();
				if (matchingAbilities.Length == 0)
					throw new InvalidOperationException(
						$"Weapon core '{core.Id}' targets missing ability '{kind}' on ship '{Id}'.");

				foreach (var ability in matchingAbilities)
				{
					var damageTier = ability.DamageUpgradeTier
						+ core.Modifiers
							.Where(modifier => modifier.Kind == ECoreModifierKind.WeaponDamageUpgradeTier)
							.Sum(modifier => modifier.Value);
					var rangeTier = ability.RangeUpgradeTier
						+ core.Modifiers
							.Where(modifier => modifier.Kind == ECoreModifierKind.WeaponRangeUpgradeTier)
							.Sum(modifier => modifier.Value);
					if (damageTier > ability.Spec.MaxDamageUpgrades || rangeTier > ability.Spec.MaxRangeUpgrades)
						throw new InvalidOperationException(
							$"Weapon core '{core.Id}' exceeds the upgrade limits for ability '{kind}'.");

					var abilityModifiers = ability.AbilityModifiers.Concat(core.Modifiers.Where(modifier =>
						modifier.IsMountedAbilityModifier())).ToArray();
					installed[ability.Mount] = new InstalledAbility(
						ability.Kind, ability.MountedOn, damageTier, rangeTier, abilityModifiers);
				}
			}

			foreach (var modifier in core.Modifiers)
			{
				// TODO: Consider refactoring this switch to make modifier application more modular.
				switch (modifier.Kind)
				{
					case ECoreModifierKind.WeaponDamageUpgradeTier or ECoreModifierKind.WeaponRangeUpgradeTier
						when core.Kind == ECoreKind.Weapon:
						break;
					case var _ when core.Kind == ECoreKind.Weapon && modifier.IsMountedAbilityModifier():
						break;
					case ECoreModifierKind.ShieldFlatPoints:
						shieldFlatPoints += modifier.Value;
						break;
					case ECoreModifierKind.ShieldPercent:
						shieldPercent = shieldPercent.Add(modifier.Value);
						break;
					case ECoreModifierKind.HullFlatPoints:
						hullFlatPoints += modifier.Value;
						break;
					case ECoreModifierKind.HullPercent:
						hullPercent = hullPercent.Add(modifier.Value);
						break;
					case ECoreModifierKind.HeatCapacityPercent:
						heatCapacityPercent = heatCapacityPercent.Add(modifier.Value);
						break;
					case ECoreModifierKind.HeatRecoveryPercent:
						heatRecoveryPercent = heatRecoveryPercent.Add(modifier.Value);
						break;
					case ECoreModifierKind.OverdriveDamagePercent:
						overdriveDamagePercent = overdriveDamagePercent.Add(modifier.Value);
						break;
					case ECoreModifierKind.WeaponDamagePercent:
						weaponDamageModifiers.Add(new CoreModifier(ECoreModifierKind.AbilityDamagePercent, modifier.Value));
						break;
					case ECoreModifierKind.ActionPoints:
						actionPoints += modifier.Value;
						break;
					case ECoreModifierKind.ManeuverPoints:
						maneuverPoints += modifier.Value;
						break;
					case ECoreModifierKind.Initiative:
						initiative += modifier.Value;
						break;
					case ECoreModifierKind.ShieldRegenerationPerTurn:
						shieldRegeneration += modifier.Value;
						break;
					case ECoreModifierKind.HeatGainPercent:
						globalHeat = globalHeat.Add(modifier.Value);
						heatModifiers.Add(new CoreModifier(ECoreModifierKind.AbilityHeatGainPercent, modifier.Value));
						break;
					case ECoreModifierKind.MovementHeatGainPercent:
						movementHeat = movementHeat.Add(modifier.Value);
						break;
					case ECoreModifierKind.ManeuverHeatGainPercent:
						maneuverHeat = maneuverHeat.Add(modifier.Value);
						break;
					default:
						throw new InvalidOperationException(
							$"Modifier '{modifier.Kind}' is not valid for {core.Kind} core '{core.Id}'.");
				}
			}
		}

		if (shieldRegeneration < 0)
			throw new InvalidOperationException("Shield regeneration cannot be negative after core modifiers.");

		var chassisTotals = ChassisBuffCatalog.Sum(Loadout.Buffs);
		var abilities = Loadout.InstalledAbilities
			.Select(ability =>
			{
				var mounted = installed[ability.Mount];
				return weaponDamageModifiers.Count == 0 && heatModifiers.Count == 0
					? mounted
					: new InstalledAbility(
						mounted.Kind,
						mounted.MountedOn,
						mounted.DamageUpgradeTier,
						mounted.RangeUpgradeTier,
						mounted.AbilityModifiers.Concat(weaponDamageModifiers).Concat(heatModifiers).ToArray());
			})
			.ToArray();
		var baseline = ShipLoadout.Create(
			Spec,
			Loadout.BaseHullPoints,
			Loadout.BaseShieldPoints,
			abilities,
			Loadout.ShieldUpgradeTiers,
			Loadout.HullUpgradeTier,
			Loadout.Buffs);
		var shields = baseline.BaseShieldPoints.Clone();
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
			shields[face] = System.Math.Max(
				0,
				shieldPercent.Scale(shields[face] + shieldFlatPoints));
		var effectiveOverdriveDamage = ShipLoadout.BaselineOverdriveDamageBonusPercent
			+ PercentStack.FromPercent(
				baseline.OverdriveDamageBonusPercent - ShipLoadout.BaselineOverdriveDamageBonusPercent)
			.Combine(overdriveDamagePercent)
			.ToPercent();
		var effectiveLoadout = baseline with
		{
			BaseHullPoints = System.Math.Max(0, hullPercent.Scale(baseline.BaseHullPoints + hullFlatPoints)),
			BaseShieldPoints = shields,
			OverdriveDamageBonusPercent = effectiveOverdriveDamage,
		};
		var currentHull = System.Math.Max(
			0,
			CurrentHullPoints + effectiveLoadout.BaseHullPoints - Loadout.BaseHullPoints);
		var currentShields = CurrentShieldPoints.Clone();
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
		{
			var delta = effectiveLoadout.BaseShieldPoints[face] - Loadout.BaseShieldPoints[face];
			currentShields[face] = System.Math.Max(0, currentShields[face] + delta);
		}

		var hullChanged = effectiveLoadout.BaseHullPoints != Loadout.BaseHullPoints;
		var shieldsChanged = !effectiveLoadout.BaseShieldPoints.Matches(Loadout.BaseShieldPoints);
		var totalActionPoints = chassisTotals.CurrentActionPoints + actionPoints;
		var totalManeuverPoints = chassisTotals.CurrentManeuverPoints + maneuverPoints;
		var maneuverability = totalActionPoints == 0 && totalManeuverPoints == 0
			? Spec.Maneuverability
			: Spec.Maneuverability.WithBudgets(
				Spec.Maneuverability.BaseActionPoints + totalActionPoints,
				Spec.Maneuverability.BaseManeuverPoints + totalManeuverPoints);
		if (!globalHeat.IsNeutral || !movementHeat.IsNeutral || !maneuverHeat.IsNeutral)
			maneuverability = maneuverability.WithHeatCosts(
				maneuverability.HeatPerActionPoint * globalHeat.Combine(movementHeat).Multiplier,
				maneuverability.HeatPerManeuverPoint * globalHeat.Combine(maneuverHeat).Multiplier);
		var heatCapacity = chassisTotals.HeatCapacityPercent.Combine(heatCapacityPercent);
		var heatRecovery = chassisTotals.HeatRecoveryPercent.Combine(heatRecoveryPercent);
		var heat = Spec.Heat;
		if (heat.Participates && (!heatCapacity.IsNeutral || !heatRecovery.IsNeutral))
		{
			heat = new GrimSpace.Units.Heat.HeatSpec(
				System.Math.Max(0, heatCapacity.Scale(Spec.Heat.EffectiveCapacity)),
				System.Math.Max(0, heatRecovery.Scale(Spec.Heat.ClearPerTurn)),
				Spec.Heat.PilotAbilityHeatCost);
		}

		return new ShipCombatConfiguration(
			effectiveLoadout,
			currentHull,
			currentShields,
			Spec.Initiative + initiative,
			maneuverability,
			heat,
			shieldRegeneration,
			hullChanged ? Loadout.BaseHullPoints : null,
			shieldsChanged ? Loadout.BaseShieldPoints.Clone() : null);
	}

	public int MissingHullPoints =>
		System.Math.Max(0, Loadout.BaseHullPoints - CurrentHullPoints);

	public int TotalCurrentShieldPoints
	{
		get
		{
			var total = 0;
			foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
				total += CurrentShieldPoints[face];
			return total;
		}
	}

	public int TotalBaseShieldPoints
	{
		get
		{
			var total = 0;
			foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
				total += Loadout.BaseShieldPoints[face];
			return total;
		}
	}

	public int MissingShieldPoints =>
		System.Math.Max(0, TotalBaseShieldPoints - TotalCurrentShieldPoints);

	public int MissingShieldPointsOnFace(ESpatialOrientation face)
	{
		var max = Loadout.BaseShieldPoints[face];
		if (max <= 0)
			return 0;

		var current = System.Math.Clamp(CurrentShieldPoints[face], 0, max);
		return max - current;
	}

	public bool TryWithHullRepaired(out ShipInstance after)
	{
		after = null!;
		if (MissingHullPoints <= 0)
			return false;

		after = new ShipInstance(Id, Spec, Loadout, Loadout.BaseHullPoints, CurrentShieldPoints.Clone(), _mountedCores);
		return true;
	}

	public bool TryWithShieldsRecharged(out ShipInstance after)
	{
		after = null!;
		if (MissingShieldPoints <= 0)
			return false;

		var shields = CurrentShieldPoints.Clone();
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
			shields[face] = Loadout.BaseShieldPoints[face];

		after = new ShipInstance(Id, Spec, Loadout, CurrentHullPoints, shields, _mountedCores);
		return true;
	}

	public bool TryWithShieldsRechargedOnFace(ESpatialOrientation face, out ShipInstance after)
	{
		after = null!;
		if (MissingShieldPointsOnFace(face) <= 0)
			return false;

		var shields = CurrentShieldPoints.Clone();
		shields[face] = Loadout.BaseShieldPoints[face];
		after = new ShipInstance(Id, Spec, Loadout, CurrentHullPoints, shields, _mountedCores);
		return true;
	}

	public bool TryWithUpgradedBaseShields(ESpatialOrientation face, out ShipInstance after)
	{
		after = null!;
		if (!Enum.IsDefined(face) || Loadout.ShieldUpgradeTiers[face] >= ShipLoadout.MaxShieldUpgradeTier)
			return false;

		var updatedLoadout = Loadout.WithUpgradedBaseShields(Spec, face);
		var shields = CurrentShieldPoints.Clone();
		shields[face] = updatedLoadout.BaseShieldPoints[face];
		after = new ShipInstance(Id, Spec, updatedLoadout, CurrentHullPoints, shields, _mountedCores);
		return true;
	}

	public bool TryWithUpgradedBaseHull(out ShipInstance after)
	{
		after = null!;
		if (Loadout.HullUpgradeTier >= ShipLoadout.MaxHullUpgradeTier)
			return false;

		var updatedLoadout = Loadout.WithUpgradedBaseHull(Spec);
		after = new ShipInstance(
			Id,
			Spec,
			updatedLoadout,
			updatedLoadout.BaseHullPoints,
			CurrentShieldPoints.Clone(),
			_mountedCores);
		return true;
	}

	public bool TryWithInstalledAbility(InstalledAbility installed, out ShipInstance after)
	{
		after = null!;
		ArgumentNullException.ThrowIfNull(installed);
		try
		{
			var updatedLoadout = Loadout.WithInstalledAbility(Spec, installed);
			after = new ShipInstance(
				Id, Spec, updatedLoadout, CurrentHullPoints, CurrentShieldPoints.Clone(), _mountedCores);
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	public bool TryWithDamageUpgraded(AbilityMount mount, out ShipInstance after)
	{
		after = null!;
		var installed = Loadout.InstalledAbilities.FirstOrDefault(a => a.Mount == mount);
		if (installed is null || installed.DamageUpgradeTier >= installed.Spec.MaxDamageUpgrades)
			return false;

		var updatedLoadout = Loadout.WithReplacedAbility(
			Spec,
			mount,
			installed.WithDamageUpgradeTier(installed.DamageUpgradeTier + 1));
		after = new ShipInstance(
			Id, Spec, updatedLoadout, CurrentHullPoints, CurrentShieldPoints.Clone(), _mountedCores);
		return true;
	}

	public bool TryWithRangeUpgraded(AbilityMount mount, out ShipInstance after)
	{
		after = null!;
		var installed = Loadout.InstalledAbilities.FirstOrDefault(a => a.Mount == mount);
		if (installed is null || installed.RangeUpgradeTier >= installed.Spec.MaxRangeUpgrades)
			return false;

		var updatedLoadout = Loadout.WithReplacedAbility(
			Spec,
			mount,
			installed.WithRangeUpgradeTier(installed.RangeUpgradeTier + 1));
		after = new ShipInstance(
			Id, Spec, updatedLoadout, CurrentHullPoints, CurrentShieldPoints.Clone(), _mountedCores);
		return true;
	}

	public bool TryWithDamageUpgradeTier(AbilityMount mount, int targetTier, out ShipInstance after)
	{
		after = null!;
		var installed = Loadout.InstalledAbilities.FirstOrDefault(a => a.Mount == mount);
		if (installed is null
			|| targetTier <= installed.DamageUpgradeTier
			|| targetTier > installed.Spec.MaxDamageUpgrades)
			return false;

		var updatedLoadout = Loadout.WithReplacedAbility(
			Spec,
			mount,
			installed.WithDamageUpgradeTier(targetTier));
		after = new ShipInstance(
			Id, Spec, updatedLoadout, CurrentHullPoints, CurrentShieldPoints.Clone(), _mountedCores);
		return true;
	}

	public bool TryWithRangeUpgradeTier(AbilityMount mount, int targetTier, out ShipInstance after)
	{
		after = null!;
		var installed = Loadout.InstalledAbilities.FirstOrDefault(a => a.Mount == mount);
		if (installed is null
			|| targetTier <= installed.RangeUpgradeTier
			|| targetTier > installed.Spec.MaxRangeUpgrades)
			return false;

		var updatedLoadout = Loadout.WithReplacedAbility(
			Spec,
			mount,
			installed.WithRangeUpgradeTier(targetTier));
		after = new ShipInstance(
			Id, Spec, updatedLoadout, CurrentHullPoints, CurrentShieldPoints.Clone(), _mountedCores);
		return true;
	}

	public bool TryWithMaxHullUpgradeTier(int targetTier, out ShipInstance after)
	{
		after = null!;
		if (targetTier <= Loadout.HullUpgradeTier || targetTier > ShipLoadout.MaxHullUpgradeTier)
			return false;

		var updatedLoadout = Loadout.WithMaxHullUpgradeTier(Spec, targetTier);
		after = new ShipInstance(
			Id,
			Spec,
			updatedLoadout,
			updatedLoadout.BaseHullPoints,
			CurrentShieldPoints.Clone(),
			_mountedCores);
		return true;
	}

	public bool TryWithMaxShieldUpgradeTier(ESpatialOrientation face, int targetTier, out ShipInstance after)
	{
		after = null!;
		if (!Enum.IsDefined(face))
			return false;

		var currentTier = Loadout.ShieldUpgradeTiers[face];
		if (targetTier <= currentTier || targetTier > ShipLoadout.MaxShieldUpgradeTier)
			return false;

		var updatedLoadout = Loadout.WithMaxShieldUpgradeTier(Spec, face, targetTier);
		var shields = CurrentShieldPoints.Clone();
		shields[face] = updatedLoadout.BaseShieldPoints[face];
		after = new ShipInstance(Id, Spec, updatedLoadout, CurrentHullPoints, shields, _mountedCores);
		return true;
	}

	public bool TryWithMaxShieldPoints(
		ESpatialOrientation face,
		int targetMaxShieldPoints,
		out ShipInstance after)
	{
		after = null!;
		if (!Enum.IsDefined(face) || targetMaxShieldPoints <= Loadout.BaseShieldPoints[face])
			return false;

		var currentTier = Loadout.ShieldUpgradeTiers[face];
		var baselineMaxShieldPoints = Loadout.BaseShieldPoints[face] - currentTier * 100;
		var targetTier = (targetMaxShieldPoints - baselineMaxShieldPoints) / 100;
		if (targetTier <= currentTier || targetTier > ShipLoadout.MaxShieldUpgradeTier)
			return false;

		var updatedLoadout = Loadout.WithMaxShieldUpgradeTier(Spec, face, targetTier);
		var shields = CurrentShieldPoints.Clone();
		shields[face] = updatedLoadout.BaseShieldPoints[face];
		after = new ShipInstance(Id, Spec, updatedLoadout, CurrentHullPoints, shields, _mountedCores);
		return true;
	}

	private static void EnsureCoreFitsSlot(ShipSpec spec, CoreSlot slot, CoreItem core)
	{
		if (!Enum.IsDefined(slot.Kind) || slot.Kind != core.Kind)
			throw new ArgumentException($"Core '{core.Id}' does not fit slot '{slot}'.", nameof(core));

		if (slot.Kind == ECoreKind.Weapon)
		{
			if (slot.AbilityKind is not { } kind
				|| !spec.Slots.Any(weaponSlot => weaponSlot.Mount.Kind == kind)
				|| core.AbilityKind != kind)
				throw new ArgumentException(
					$"Weapon core '{core.Id}' is incompatible with slot '{slot}' on chassis '{spec.Chassis}'.",
					nameof(core));
		}
		else if (slot.AbilityKind is not null)
		{
			throw new ArgumentException(
				$"Non-weapon core slot '{slot.Kind}' cannot target an ability.",
				nameof(slot));
		}
	}
}
