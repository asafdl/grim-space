using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem.Ids;

namespace GrimSpace.Tests.Run.Items;

[IntegrationTestSuite]
public sealed class InventoryTests
{
	private const string OwnerA = "fleet-a";
	private const string OwnerB = "fleet-b";

	[Fact]
	public void BuzzRegistration_PreservesSeededShieldsInBattleAndSave()
	{
		var inventory = new Inventory();
		inventory.Register(new ShipSpawnDeclaration("buzz-1", EType.Buzz, RollSeed: 42), OwnerA);
		var ship = inventory.Get("buzz-1");
		var restored = SaveDtoMapper.RestoreShip(SaveDtoMapper.CaptureShip(ship));
		var battleState = State.FromShipInstance(
			restored, new Coord(2, 3, 4), Coord.Forward, Coord.Up, "parent");

		Assert.Equal("buzz", UnitTypeSlug.For(ship.Spec.Chassis));
		Assert.True(ship.Loadout.BaseShieldPoints.Matches(restored.Loadout.BaseShieldPoints));
		Assert.True(ship.Loadout.BaseShieldPoints.Matches(battleState.Loadout.BaseShieldPoints));
		Assert.True(ship.CurrentShieldPoints.Matches(battleState.CurrentShieldPoints));
		Assert.Equal(EShipGearTier.T0, ShipLoadoutGearTier.FromLoadout(restored.Loadout, EType.Buzz));
		Assert.IsType<StingDef>(Assert.Single(Capabilities.AbilitiesFor(EType.Buzz)));
	}

	[Fact]
	public void Register_IsNoOpWhenShipAlreadyRegistered()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter);

		inventory.Register(ship, OwnerA);
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerA);

		Assert.Single(inventory.All);
		Assert.Equal(EType.Fighter, inventory.Get("fighter-a").Spec.Chassis);
	}

	[Fact]
	public void Register_ThrowsWhenSecondCallDiffersByChassis()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerA);

		Assert.Throws<InvalidOperationException>(() =>
			inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.RepurposedMiner), OwnerA));
	}

	[Fact]
	public void Register_ThrowsWhenSecondCallDiffersByOwner()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerA);

		Assert.Throws<InvalidOperationException>(() =>
			inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerB));
	}

	[Fact]
	public void Register_AllowsLooseAndMountedCoresAndTracksTheirOwner()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter);
		var mount = ship.Loadout.InstalledAbilities
			.Single(ability => ability.Kind == EAbilityKind.LightningCannon)
			.Mount;
		var mountedCore = new CoreItem(
			"mounted-core",
			ECoreKind.Weapon,
			1,
			[ new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1) ],
			EAbilityKind.LightningCannon);
		var equippedShip = new ShipInstance(
			ship.Id,
			ship.Spec,
			ship.Loadout,
			ship.CurrentHullPoints,
			ship.CurrentShieldPoints,
			[ KeyValuePair.Create(new CoreSlot(ECoreKind.Weapon, mount.Kind), mountedCore) ]);
		var stashedCore = new CoreItem(
			"stashed-shield",
			ECoreKind.Shield,
			1,
			[ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30) ]);

		inventory.Register(equippedShip, OwnerA);
		inventory.Register(stashedCore, OwnerA);

		Assert.Equal(3, inventory.ItemsOwnedBy(OwnerA).Count);
		Assert.True(inventory.GetItem("mounted-core") is CoreItem);
		Assert.True(inventory.GetItem("stashed-shield") is CoreItem);
		Assert.True(inventory.IsOwnedBy("mounted-core", OwnerA));
		Assert.True(inventory.IsOwnedBy("stashed-shield", OwnerA));
	}

	[Fact]
	public void EquipCore_InstallsStashedCoreAndRejectsUnequipAndRemoval()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter);
		var core = new CoreItem(
			"shield-core",
			ECoreKind.Shield,
			1,
			[ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30) ]);
		inventory.Register(ship, OwnerA);
		inventory.Register(core, OwnerA);
		var slot = new CoreSlot(ECoreKind.Shield);

		inventory.EquipCore(core.Id, ship.Id, slot);

		Assert.Equal(core.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.True(inventory.IsOwnedBy(core.Id, OwnerA));
		Assert.DoesNotContain(inventory.RootItems, item => item.Id == core.Id);

		Assert.Throws<InvalidOperationException>(() => inventory.UnequipCore(core.Id));
		Assert.Throws<InvalidOperationException>(() => inventory.Remove(core.Id));
		Assert.Equal(core.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.DoesNotContain(inventory.RootItems, item => item.Id == core.Id);
	}

	[Fact]
	public void EquipCore_RejectsMovingMountedCoreBetweenShips()
	{
		var inventory = new Inventory();
		var sourceShip = ShipInstance.FromCatalog("fighter-a", EType.Fighter);
		var targetShip = ShipInstance.FromCatalog("fighter-b", EType.Fighter);
		var core = new CoreItem(
			"shield-core",
			ECoreKind.Shield,
			1,
			[ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30) ]);
		var slot = new CoreSlot(ECoreKind.Shield);
		inventory.Register(sourceShip, OwnerA);
		inventory.Register(targetShip, OwnerA);
		inventory.Register(core, OwnerA);
		inventory.EquipCore(core.Id, sourceShip.Id, slot);

		Assert.Throws<InvalidOperationException>(() => inventory.EquipCore(core.Id, targetShip.Id, slot));
		inventory.EquipCore(core.Id, sourceShip.Id, slot);
		Assert.Equal(core.Id, inventory.Get(sourceShip.Id).MountedCores[slot].Id);
		Assert.Empty(inventory.Get(targetShip.Id).MountedCores);
		Assert.True(inventory.IsOwnedBy(core.Id, OwnerA));
	}

	[Fact]
	public void EquipCore_RejectsInvalidOrOccupiedSlotWithoutMovingCore()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter);
		var mountedCore = new CoreItem(
			"mounted-shield",
			ECoreKind.Shield,
			1,
			[ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30) ]);
		var stashedCore = new CoreItem(
			"stashed-shield",
			ECoreKind.Shield,
			1,
			[ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 20) ]);
		var slot = new CoreSlot(ECoreKind.Shield);
		inventory.Register(ship, OwnerA);
		inventory.Register(mountedCore, OwnerA);
		inventory.Register(stashedCore, OwnerA);
		inventory.EquipCore(mountedCore.Id, ship.Id, slot);

		Assert.Throws<ArgumentException>(() =>
			inventory.EquipCore(stashedCore.Id, ship.Id, new CoreSlot(ECoreKind.Generator)));
		Assert.Throws<InvalidOperationException>(() =>
			inventory.EquipCore(stashedCore.Id, ship.Id, slot));

		Assert.Equal(mountedCore.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.IsType<CoreItem>(inventory.GetItem(stashedCore.Id));
	}

	[Fact]
	public void ReplaceCore_DestroysOldWeaponCoreAndInstallsReplacement()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("gunship", EType.Gunship);
		var slot = new CoreSlot(ECoreKind.Weapon, EAbilityKind.LightningCannon);
		var first = new CoreItem("first", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.AbilityDamageFlat, 10)], EAbilityKind.LightningCannon);
		var second = new CoreItem("second", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.AbilityDamageFlat, 20)], EAbilityKind.LightningCannon);
		inventory.Register(ship, OwnerA);
		inventory.Register(first, OwnerA);
		inventory.Register(second, OwnerA);
		inventory.EquipCore(first.Id, ship.Id, slot);

		inventory.ReplaceCore(second.Id, ship.Id, slot, first.Id);

		Assert.Equal(second.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.False(inventory.TryGetItem(first.Id, out _));
		Assert.DoesNotContain(inventory.RootItems, item => item.Id == second.Id);
		Assert.True(inventory.IsOwnedBy(second.Id, OwnerA));
	}

	[Fact]
	public void ReplaceCore_RejectsStaleIncompatibleAndForeignReplacementWithoutChanges()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var slot = new CoreSlot(ECoreKind.Shield);
		var oldCore = new CoreItem("old", ECoreKind.Shield, 1,
			[new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 10)]);
		var replacement = new CoreItem("replacement", ECoreKind.Shield, 1,
			[new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 20)]);
		var wrongKind = new CoreItem("wrong-kind", ECoreKind.Generator, 1,
			[new CoreModifier(ECoreModifierKind.HeatCapacityPercent, 10)]);
		var foreign = new CoreItem("foreign", ECoreKind.Shield, 1,
			[new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30)]);
		inventory.Register(ship, OwnerA);
		inventory.Register(oldCore, OwnerA);
		inventory.Register(replacement, OwnerA);
		inventory.Register(wrongKind, OwnerA);
		inventory.Register(foreign, OwnerB);
		Assert.Throws<InvalidOperationException>(() => inventory.ReplaceCore(replacement.Id, ship.Id, slot, oldCore.Id));
		inventory.EquipCore(oldCore.Id, ship.Id, slot);

		Assert.Throws<InvalidOperationException>(() => inventory.ReplaceCore(replacement.Id, ship.Id, slot, "stale"));
		Assert.Throws<ArgumentException>(() => inventory.ReplaceCore(wrongKind.Id, ship.Id, slot, oldCore.Id));
		Assert.Throws<InvalidOperationException>(() => inventory.ReplaceCore(foreign.Id, ship.Id, slot, oldCore.Id));
		Assert.Throws<InvalidOperationException>(() => inventory.ReplaceCore(oldCore.Id, ship.Id, slot, oldCore.Id));

		Assert.Equal(oldCore.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.Contains(inventory.RootItems, item => item.Id == replacement.Id);
		Assert.Contains(inventory.RootItems, item => item.Id == wrongKind.Id);
		Assert.Contains(inventory.RootItems, item => item.Id == foreign.Id);
	}

	[Fact]
	public void Update_RejectsChangesToMountedCores()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var slot = new CoreSlot(ECoreKind.Shield);
		var core = new CoreItem("shield", ECoreKind.Shield, 1,
			[new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 10)]);
		inventory.Register(ship, OwnerA);
		inventory.Register(core, OwnerA);
		Assert.Throws<InvalidOperationException>(() => inventory.Update(ship.WithCoreAtSlot(slot, core)));
		inventory.EquipCore(core.Id, ship.Id, slot);
		Assert.Throws<InvalidOperationException>(() => inventory.Update(ship));
		var updated = inventory.Get(ship.Id).Clone();
		updated.CurrentHullPoints = 1;
		inventory.Update(updated);
		Assert.Equal(core.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.Equal(1, inventory.Get(ship.Id).CurrentHullPoints);
	}

	[Fact]
	public void Remove_ShipDropsMountedCoresButLeavesStashedCores()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter);
		var mount = ship.Loadout.InstalledAbilities
			.Single(ability => ability.Kind == EAbilityKind.LightningCannon)
			.Mount;
		var mountedCore = new CoreItem(
			"mounted-core",
			ECoreKind.Weapon,
			1,
			[ new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1) ],
			EAbilityKind.LightningCannon);
		inventory.Register(
			new ShipInstance(
				ship.Id,
				ship.Spec,
				ship.Loadout,
				ship.CurrentHullPoints,
				ship.CurrentShieldPoints,
				[ KeyValuePair.Create(new CoreSlot(ECoreKind.Weapon, mount.Kind), mountedCore) ]),
			OwnerA);
		inventory.Register(
			new CoreItem("stashed-core", ECoreKind.Shield, 1, [ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30) ]),
			OwnerA);

		inventory.Remove("fighter-a");

		Assert.False(inventory.TryGetItem("mounted-core", out _));
		Assert.True(inventory.TryGetItem("stashed-core", out _));
	}

	[Fact]
	public void Register_PlayerShipUsesBaselineWhileNonPlayerKeepsGearTierRolls()
	{
		var inventory = new Inventory();
		var declaration = new ShipSpawnDeclaration(
			"tiered-ship",
			EType.Fighter,
			EShipGearTier.T3,
			RollSeed: 17);

		inventory.Register(declaration, StarSystemActorIds.PlayerFleet);
		inventory.Register(declaration with { ShipId = "enemy-tiered-ship" }, OwnerB);

		Assert.Empty(inventory.Get("tiered-ship").Loadout.Buffs);
		Assert.NotEmpty(inventory.Get("enemy-tiered-ship").Loadout.Buffs);
	}

	[Fact]
	public void Update_ReplacesRegisteredShip()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerA);
		var upgraded = ShipInstance.FromCatalog("fighter-a", EType.RepurposedMiner);

		inventory.Update(upgraded);

		Assert.Equal(EType.RepurposedMiner, inventory.Get("fighter-a").Spec.Chassis);
		Assert.True(inventory.IsOwnedBy("fighter-a", OwnerA));
	}

	[Fact]
	public void Update_ThrowsWhenShipNotRegistered()
	{
		var inventory = new Inventory();

		Assert.Throws<KeyNotFoundException>(() =>
			inventory.Update(ShipInstance.FromCatalog("missing", EType.Fighter)));
	}

	[Fact]
	public void Remove_DropsRegisteredShip()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerA);

		inventory.Remove("fighter-a");

		Assert.Empty(inventory.All);
		Assert.False(inventory.TryGet("fighter-a", out _));
	}

	[Fact]
	public void Remove_ThrowsWhenShipNotRegistered()
	{
		var inventory = new Inventory();

		Assert.Throws<KeyNotFoundException>(() => inventory.Remove("missing"));
	}

	[Fact]
	public void Clone_ReflectsRegistryEditsBeforeEnlistment()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerA);
		inventory.Get("fighter-a").CurrentHullPoints = 1;

		var copy = inventory.Get("fighter-a").Clone();

		Assert.Equal(1, copy.CurrentHullPoints);
	}

	[Fact]
	public void Matches_ReturnsFalseForMissingShip()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter);
		Assert.False(inventory.Matches("fighter-a", ship));
	}

	[Fact]
	public void Matches_ReturnsTrueWhenRegisteredShipMatchesSnapshot()
	{
		var inventory = new Inventory();
		var ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter);
		inventory.Register(ship, OwnerA);
		Assert.True(inventory.Matches("fighter-a", ship.Clone()));
	}

	[Fact]
	public void ApplyHandoff_UpdatesVitals()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("repurposed-miner-a", EType.RepurposedMiner), OwnerA);
		var shields = ShipCatalog.NewRunLoadoutFor(EType.RepurposedMiner).BaseShieldPoints.Clone();
		shields[GrimSpace.Math.Grid.ESpatialOrientation.Forward] = 1;

		inventory.ApplyHandoff(new GrimSpace.Battle.Objectives.UnitStateHandoff(
			"repurposed-miner-a",
			EType.RepurposedMiner,
			0,
			shields));

		Assert.Equal(0, inventory.Get("repurposed-miner-a").CurrentHullPoints);
		Assert.Equal(1, inventory.Get("repurposed-miner-a").CurrentShieldPoints[GrimSpace.Math.Grid.ESpatialOrientation.Forward]);
	}

	[Fact]
	public void OwnershipQueries_ReflectRegisteredOwner()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), StarSystemActorIds.PlayerFleet);
		inventory.Register(ShipInstance.FromCatalog("miner-a", EType.RepurposedMiner), OwnerB);

		Assert.True(inventory.TryGetOwnerId("fighter-a", out var owner));
		Assert.Equal(StarSystemActorIds.PlayerFleet, owner);
		Assert.True(inventory.IsPlayerOwned("fighter-a"));
		Assert.False(inventory.IsPlayerOwned("miner-a"));
		Assert.Equal(["fighter-a"], inventory.ShipsOwnedBy(StarSystemActorIds.PlayerFleet).Select(s => s.Id));
		Assert.Equal(["miner-a"], inventory.ShipsOwnedBy(OwnerB).Select(s => s.Id));
	}

	[Fact]
	public void CaptureRestoreSnapshot_PreservesOwnerId()
	{
		var inventory = new Inventory();
		inventory.Register(ShipInstance.FromCatalog("fighter-a", EType.Fighter), OwnerA);
		inventory.Get("fighter-a").CurrentHullPoints = 2;

		var snapshot = inventory.CaptureSnapshot();
		var restored = new Inventory();
		restored.RestoreSnapshot(snapshot);

		Assert.True(restored.IsOwnedBy("fighter-a", OwnerA));
		Assert.Equal(2, restored.Get("fighter-a").CurrentHullPoints);
	}
}
