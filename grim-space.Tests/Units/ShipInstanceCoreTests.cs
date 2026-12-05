using GrimSpace.Math.Grid;
using GrimSpace.Battle.Units;
using GrimSpace.Run.Persistence;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem;

namespace GrimSpace.Tests.Units;

public sealed class ShipInstanceCoreTests
{
	[Fact]
	public void CreateCombatConfiguration_AppliesWeaponCoreToItsCompatibleMount()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var installed = Assert.Single(
			baseline.Loadout.InstalledAbilities,
			ability => ability.Kind == EAbilityKind.LightningCannon);
		var core = new CoreItem(
			"lightning-core",
			ECoreKind.Weapon,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1) ],
			EAbilityKind.LightningCannon);
		var ship = WithCore(baseline, new CoreSlot(ECoreKind.Weapon, installed.Kind), core);

		var combat = ship.CreateCombatConfiguration();

		Assert.Equal(
			installed.DamageUpgradeTier + 1,
			combat.Loadout.InstalledAbilities.Single(ability => ability.Mount == installed.Mount).DamageUpgradeTier);
		Assert.Equal(
			installed.RangeUpgradeTier,
			combat.Loadout.InstalledAbilities.Single(ability => ability.Mount == installed.Mount).RangeUpgradeTier);
		Assert.Equal(0, ship.Loadout.InstalledAbilities.Single(ability => ability.Mount == installed.Mount).DamageUpgradeTier);

		var battleState = State.FromShipInstance(ship, Coord.Zero);
		Assert.Equal(combat.Loadout.InstalledAbilities, battleState.Loadout.InstalledAbilities);
	}

	[Fact]
	public void WeaponCore_AppliesOnceToEveryMatchingMountAndSurvivesSave()
	{
		var baseline = ShipInstance.FromCatalog("gunship", EType.Gunship);
		var core = new CoreItem(
			"lightning-core", ECoreKind.Weapon, 4,
			[
				new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1),
				new CoreModifier(ECoreModifierKind.AbilityDamageFlat, 30),
				new CoreModifier(ECoreModifierKind.AbilityHeatGainPercent, -20),
				new CoreModifier(ECoreModifierKind.Initiative, 5),
			], EAbilityKind.LightningCannon);
		var slot = new CoreSlot(ECoreKind.Weapon, EAbilityKind.LightningCannon);
		var ship = WithCore(baseline, slot, core);
		var restored = SaveDtoMapper.RestoreShip(SaveDtoMapper.CaptureShip(ship));

		Assert.True(core.Matches(restored.MountedCores[slot]));
		var combat = restored.CreateCombatConfiguration();
		var cannons = combat.Loadout.InstalledAbilities
			.Where(ability => ability.Kind == EAbilityKind.LightningCannon).ToArray();
		Assert.Equal(2, cannons.Length);
		Assert.Equal(cannons[0].Spec, cannons[1].Spec);
		Assert.All(cannons, cannon =>
		{
			Assert.Equal(1, cannon.DamageUpgradeTier);
			Assert.Equal(((LightningCannonSpec)AbilitySpec.Create(EAbilityKind.LightningCannon, 1, 0)).Damage + 30,
				((LightningCannonSpec)cannon.Spec).Damage);
			Assert.Equal(16m, cannon.Spec.HeatGenerated);
		});
		Assert.Equal(baseline.Spec.Initiative + 5, combat.Initiative);
		Assert.All(baseline.Loadout.InstalledAbilities.Where(a => a.Kind == EAbilityKind.LightningCannon),
			ability => Assert.Equal(0, ability.DamageUpgradeTier));
	}

	[Theory]
	[InlineData(EAbilityKind.LightningCannon, 200)]
	[InlineData(EAbilityKind.VoidBombLauncher, 100)]
	public void MountedAbilityDamage_SurvivesBattleSave(
		EAbilityKind kind,
		int baseDamage)
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var mount = baseline.Loadout.InstalledAbilities.Single(ability => ability.Kind == kind).Mount;
		var core = new CoreItem(
			"weapon", ECoreKind.Weapon, 3,
			[
				new CoreModifier(ECoreModifierKind.AbilityDamageFlat, 30),
				new CoreModifier(ECoreModifierKind.AbilityDamagePercent, 20),
				new CoreModifier(ECoreModifierKind.WeaponDamagePercent, 15),
			], kind);
		var ship = WithCore(baseline, new CoreSlot(ECoreKind.Weapon, mount.Kind), core);
		var battleState = State.FromShipInstance(ship, Coord.Zero);

		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(battleState));
		var ability = restored.FindInstalled(kind, mount.Facet)!;
		var damage = ability.Spec switch
		{
			LightningCannonSpec cannon => cannon.Damage,
			VoidBombLauncherSpec launcher => launcher.BlastDamage,
			_ => throw new InvalidOperationException(),
		};

		Assert.Equal((int)System.Math.Round((baseDamage + 30) * 1.35m, MidpointRounding.AwayFromZero), damage);
		Assert.Equal(0, restored.Loadout.WeaponDamagePercent);
		Assert.Equal(battleState.Loadout.InstalledAbilities, restored.Loadout.InstalledAbilities);
		Assert.Empty(baseline.Loadout.InstalledAbilities.Single(a => a.Mount == mount).AbilityModifiers);
	}

	[Fact]
	public void LightningCoreModifiers_SurviveBattleSaveAndReduceFalloffMultiplicatively()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var mount = baseline.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.LightningCannon).Mount;
		var core = new CoreItem(
			"lightning", ECoreKind.Weapon, 5,
			[
				new CoreModifier(ECoreModifierKind.LightningBeamRange, 2),
				new CoreModifier(ECoreModifierKind.LightningChainCount, 1),
				new CoreModifier(ECoreModifierKind.LightningChainRange, 1),
				new CoreModifier(ECoreModifierKind.LightningChainFalloffReductionPercent, 20),
				new CoreModifier(ECoreModifierKind.LightningChainFalloffReductionPercent, 20),
			], EAbilityKind.LightningCannon);
		var state = State.FromShipInstance(WithCore(baseline, new CoreSlot(ECoreKind.Weapon, mount.Kind), core), Coord.Zero);

		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(state));
		var spec = Assert.IsType<LightningCannonSpec>(restored.FindInstalled(mount.Kind, mount.Facet)!.Spec);

		Assert.Equal(9, spec.LineLength);
		Assert.Equal(2, spec.MaxChains);
		Assert.Equal(4, spec.ChainRange);
		Assert.Equal(16, spec.ChainFalloffPercentPerHop);
		Assert.Equal(LightningCannonSpec.Baseline, baseline.Loadout.InstalledAbilities.Single(a => a.Mount == mount).Spec);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(100)]
	public void LightningFalloffReduction_RejectsInvalidPercent(int reduction)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new CoreItem(
			"lightning", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.LightningChainFalloffReductionPercent, reduction)],
			EAbilityKind.LightningCannon));
	}

	[Theory]
	[InlineData(98, 1)]
	[InlineData(99, 0)]
	public void LightningFalloffReduction_RoundsRemainingFalloff(int reduction, int expected)
	{
		var ability = new InstalledAbility(
			EAbilityKind.LightningCannon, ESpatialOrientation.Forward,
			abilityModifiers: [new CoreModifier(ECoreModifierKind.LightningChainFalloffReductionPercent, reduction)]);

		Assert.Equal(expected, Assert.IsType<LightningCannonSpec>(ability.Spec).ChainFalloffPercentPerHop);
	}

	[Theory]
	[InlineData(1, 59)]
	[InlineData(25, 45)]
	[InlineData(99, 1)]
	public void VoidBombHeatCostReduction_HasMinimumOne(int reduction, int expected)
	{
		var ability = new InstalledAbility(
			EAbilityKind.VoidBombLauncher, ESpatialOrientation.Ventral,
			abilityModifiers: [new CoreModifier(ECoreModifierKind.VoidBombHeatCostReductionPercent, reduction)]);

		Assert.Equal(expected, Assert.IsType<VoidBombLauncherSpec>(ability.Spec).HeatCost);
	}

	[Theory]
	[InlineData(ECoreModifierKind.VoidBombFuelTurns)]
	[InlineData(ECoreModifierKind.VoidBombBlastRadius)]
	[InlineData(ECoreModifierKind.VoidBombMovementActionPoints)]
	public void VoidBombModifiers_RejectNegativeEffectiveParameters(ECoreModifierKind kind)
	{
		Assert.Throws<InvalidOperationException>(() => new InstalledAbility(
			EAbilityKind.VoidBombLauncher, ESpatialOrientation.Ventral,
			abilityModifiers: [new CoreModifier(kind, -10)]));
	}

	[Theory]
	[InlineData(ECoreModifierKind.SwarmBurstRange)]
	[InlineData(ECoreModifierKind.SwarmUsesPerTurn)]
	public void SwarmModifiers_RejectNegativeEffectiveParameters(ECoreModifierKind kind)
	{
		Assert.Throws<InvalidOperationException>(() => new InstalledAbility(
			EAbilityKind.ScrapDroneSwarm, ESpatialOrientation.Port,
			abilityModifiers: [new CoreModifier(kind, -10)]));
	}

	[Fact]
	public void SwarmHealing_RejectsFullReduction()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new CoreItem(
			"swarm", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.SwarmHealingPercent, -100)],
			EAbilityKind.ScrapDroneSwarm));
	}

	[Theory]
	[InlineData(EAbilityKind.Ram, ECoreModifierKind.RamRange)]
	[InlineData(EAbilityKind.Ram, ECoreModifierKind.RamUsesPerTurn)]
	[InlineData(EAbilityKind.HighVelocityRod, ECoreModifierKind.RodRange)]
	[InlineData(EAbilityKind.HighVelocityRod, ECoreModifierKind.RodHullBreachDamagePercent)]
	[InlineData(EAbilityKind.HighVelocityRod, ECoreModifierKind.RodUsesPerTurn)]
	[InlineData(EAbilityKind.RoadsWeDontNeedRoads, ECoreModifierKind.TeleportRange)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopRange)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopArea)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopDurationTicks)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopRecoilCells)]
	[InlineData(EAbilityKind.ProtectionDrone, ECoreModifierKind.ProtectionDroneDuration)]
	public void AbilityModifiers_RejectNegativeEffectiveParameters(EAbilityKind ability, ECoreModifierKind kind)
	{
		Assert.Throws<InvalidOperationException>(() => new InstalledAbility(
			ability, ESpatialOrientation.Forward,
			abilityModifiers: [new CoreModifier(kind, -1000)]));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(100)]
	public void ProtectionDroneReduction_RejectsInvalidPercent(int reduction)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new CoreItem(
			"drone", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.ProtectionDroneDamageReductionPercent, reduction)],
			EAbilityKind.ProtectionDrone));
	}

	[Fact]
	public void ProtectionDroneReduction_StacksMultiplicatively()
	{
		var ability = new InstalledAbility(
			EAbilityKind.ProtectionDrone, ESpatialOrientation.Forward,
			abilityModifiers:
			[
				new CoreModifier(ECoreModifierKind.ProtectionDroneDamageReductionPercent, 20),
				new CoreModifier(ECoreModifierKind.ProtectionDroneDamageReductionPercent, 20),
			]);

		Assert.Equal(58, Assert.IsType<ProtectionDroneSpec>(ability.Spec).DamageTakenPercent);
	}

	[Fact]
	public void ProtectionDroneReduction_RejectsRoundedFullImmunity()
	{
		Assert.Throws<InvalidOperationException>(() => new InstalledAbility(
			EAbilityKind.ProtectionDrone, ESpatialOrientation.Forward,
			abilityModifiers:
			[
				new CoreModifier(ECoreModifierKind.ProtectionDroneDamageReductionPercent, 99),
				new CoreModifier(ECoreModifierKind.ProtectionDroneDamageReductionPercent, 99),
			]));
	}

	[Fact]
	public void ProtectionDroneDuration_RejectsZero()
	{
		Assert.Throws<InvalidOperationException>(() => new InstalledAbility(
			EAbilityKind.ProtectionDrone, ESpatialOrientation.Forward,
			abilityModifiers: [new CoreModifier(ECoreModifierKind.ProtectionDroneDuration, -2)]));
	}

	[Fact]
	public void ProtectionDroneHeatCostReduction_HasMinimumOne()
	{
		var ability = new InstalledAbility(
			EAbilityKind.ProtectionDrone, ESpatialOrientation.Forward,
			abilityModifiers: [new CoreModifier(ECoreModifierKind.ProtectionDroneHeatCostReductionPercent, 99)]);

		Assert.Equal(1, Assert.IsType<ProtectionDroneSpec>(ability.Spec).HeatCost);
	}

	[Fact]
	public void GoopDuration_RejectsZeroTicks()
	{
		Assert.Throws<InvalidOperationException>(() => new InstalledAbility(
			EAbilityKind.GoopGun, ESpatialOrientation.Retro,
			abilityModifiers: [new CoreModifier(ECoreModifierKind.GoopDurationTicks, -2)]));
	}

	[Theory]
	[InlineData(1, 40)]
	[InlineData(25, 30)]
	[InlineData(99, 1)]
	public void GoopHeatCostReduction_HasMinimumOne(int reduction, int expected)
	{
		var ability = new InstalledAbility(
			EAbilityKind.GoopGun, ESpatialOrientation.Retro,
			abilityModifiers: [new CoreModifier(ECoreModifierKind.GoopHeatCostReductionPercent, reduction)]);

		Assert.Equal(expected, Assert.IsType<GoopGunSpec>(ability.Spec).HeatCost);
	}

	[Theory]
	[InlineData(1, 69)]
	[InlineData(25, 53)]
	[InlineData(99, 1)]
	public void TeleportHeatCostReduction_RoundsAndClamps(int reduction, int expected)
	{
		var ability = new InstalledAbility(
			EAbilityKind.RoadsWeDontNeedRoads, ESpatialOrientation.Forward,
			abilityModifiers: [new CoreModifier(ECoreModifierKind.TeleportHeatCostReductionPercent, reduction)]);

		Assert.Equal(expected, Assert.IsType<RoadsWeDontNeedRoadsSpec>(ability.Spec).HeatCost);
	}

	[Fact]
	public void CreateCombatConfiguration_AppliesShieldAndGeneratorModifiers()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var shieldCore = new CoreItem(
			"shield-core",
			ECoreKind.Shield,
			tier: 2,
			[
				new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30),
				new CoreModifier(ECoreModifierKind.ShieldPercent, 15),
			]);
		var generatorCore = new CoreItem(
			"generator-core",
			ECoreKind.Generator,
			tier: 3,
			[
				new CoreModifier(ECoreModifierKind.HullPercent, 15),
				new CoreModifier(ECoreModifierKind.HeatCapacityPercent, 20),
				new CoreModifier(ECoreModifierKind.ActionPoints, 1),
			]);
		var ship = new ShipInstance(
			baseline.Id,
			baseline.Spec,
			baseline.Loadout,
			baseline.CurrentHullPoints,
			baseline.CurrentShieldPoints,
			[
				KeyValuePair.Create(new CoreSlot(ECoreKind.Shield), shieldCore),
				KeyValuePair.Create(new CoreSlot(ECoreKind.Generator), generatorCore),
			]);

		var combat = ship.CreateCombatConfiguration();

		Assert.Equal(
			ChassisBuffCatalog.Scale(baseline.Loadout.BaseShieldPoints[ESpatialOrientation.Forward] + 30, 115),
			combat.Loadout.BaseShieldPoints[ESpatialOrientation.Forward]);
		Assert.Equal(
			ChassisBuffCatalog.Scale(baseline.Loadout.BaseHullPoints, 115),
			combat.Loadout.BaseHullPoints);
		Assert.Equal(combat.Loadout.BaseHullPoints, combat.CurrentHullPoints);
		Assert.Equal(
			baseline.Spec.Maneuverability.BaseActionPoints + 1,
			combat.Maneuverability.BaseActionPoints);
		Assert.Equal(
			ChassisBuffCatalog.Scale(baseline.Spec.Heat.EffectiveCapacity, 120),
			combat.Heat.EffectiveCapacity);
		Assert.Equal(baseline.Loadout.BaseHullPoints, combat.HandoffBaseHullPoints);
		Assert.True(combat.HandoffBaseShieldPoints!.Matches(baseline.Loadout.BaseShieldPoints));
	}

	[Fact]
	public void ShieldRegeneration_RejectsNegativeEffectiveAmount()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var core = new CoreItem("shield", ECoreKind.Shield, 1,
			[new CoreModifier(ECoreModifierKind.ShieldRegenerationPerTurn, -1)]);
		var ship = WithCore(baseline, new CoreSlot(ECoreKind.Shield), core);

		Assert.Throws<InvalidOperationException>(() => ship.CreateCombatConfiguration());
	}

	[Fact]
	public void CreateCombatConfiguration_CombinesSharedModifiersAcrossCoreKinds()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var mount = baseline.Loadout.InstalledAbilities
			.Single(ability => ability.Kind == EAbilityKind.LightningCannon).Mount;
		var weapon = new CoreItem(
			"weapon", ECoreKind.Weapon, 2,
			[
				new CoreModifier(ECoreModifierKind.WeaponDamagePercent, 20),
				new CoreModifier(ECoreModifierKind.Initiative, 5),
			], EAbilityKind.LightningCannon);
		var shield = new CoreItem(
			"shield", ECoreKind.Shield, 3,
			[
				new CoreModifier(ECoreModifierKind.HullFlatPoints, 50),
				new CoreModifier(ECoreModifierKind.HullPercent, 15),
				new CoreModifier(ECoreModifierKind.HeatCapacityPercent, 20),
			]);
		var generator = new CoreItem(
			"generator", ECoreKind.Generator, 3,
			[
				new CoreModifier(ECoreModifierKind.HullPercent, 15),
				new CoreModifier(ECoreModifierKind.ShieldPercent, 15),
				new CoreModifier(ECoreModifierKind.Initiative, 3),
			]);
		var ship = new ShipInstance(
			baseline.Id, baseline.Spec, baseline.Loadout,
			baseline.CurrentHullPoints, baseline.CurrentShieldPoints,
			[
				KeyValuePair.Create(new CoreSlot(ECoreKind.Weapon, mount.Kind), weapon),
				KeyValuePair.Create(new CoreSlot(ECoreKind.Shield), shield),
				KeyValuePair.Create(new CoreSlot(ECoreKind.Generator), generator),
			]);

		var combat = ship.CreateCombatConfiguration();
		var battleState = State.FromShipInstance(ship, Coord.Zero);

		Assert.Equal(325, combat.Loadout.BaseHullPoints);
		Assert.Equal(325, combat.CurrentHullPoints);
		Assert.Equal(115, combat.Loadout.BaseShieldPoints[ESpatialOrientation.Forward]);
		Assert.Equal(120, combat.Heat.EffectiveCapacity);
		Assert.Equal(0, combat.Loadout.WeaponDamagePercent);
		Assert.Equal(240, Assert.IsType<LightningCannonSpec>(
			combat.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.LightningCannon).Spec).Damage);
		Assert.Equal(120, Assert.IsType<VoidBombLauncherSpec>(
			combat.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.VoidBombLauncher).Spec).BlastDamage);
		Assert.Equal(baseline.Spec.Initiative + 8, battleState.Initiative);
		Assert.Equal(baseline.Loadout.BaseHullPoints, combat.HandoffBaseHullPoints);
		Assert.Equal(200, ship.Loadout.BaseHullPoints);
	}

	[Fact]
	public void CreateCombatConfiguration_AddsPercentBonusesAndMultipliesReductions()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var shieldSlot = new CoreSlot(ECoreKind.Shield);
		var growthCore = new CoreItem(
			"growth-shield",
			ECoreKind.Shield,
			tier: 2,
			[
				new CoreModifier(ECoreModifierKind.ShieldPercent, 15),
				new CoreModifier(ECoreModifierKind.ShieldPercent, 15),
			]);
		var reductionCore = new CoreItem(
			"reduction-shield",
			ECoreKind.Shield,
			tier: 2,
			[
				new CoreModifier(ECoreModifierKind.ShieldPercent, -20),
				new CoreModifier(ECoreModifierKind.ShieldPercent, -20),
			]);

		var growthLoadout = WithCore(baseline, shieldSlot, growthCore)
			.CreateCombatConfiguration()
			.Loadout;
		var reductionLoadout = WithCore(baseline, shieldSlot, reductionCore)
			.CreateCombatConfiguration()
			.Loadout;

		Assert.Equal(
			ChassisBuffCatalog.Scale(baseline.Loadout.BaseShieldPoints[ESpatialOrientation.Forward], 130),
			growthLoadout.BaseShieldPoints[ESpatialOrientation.Forward]);
		Assert.Equal(
			ChassisBuffCatalog.Scale(baseline.Loadout.BaseShieldPoints[ESpatialOrientation.Forward], 64),
			reductionLoadout.BaseShieldPoints[ESpatialOrientation.Forward]);
	}

	[Fact]
	public void Constructor_RejectsWeaponCoreOnIncompatibleMount()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var mount = baseline.Loadout.InstalledAbilities
			.Single(ability => ability.Kind == EAbilityKind.LightningCannon)
			.Mount;
		var core = new CoreItem(
			"ram-core",
			ECoreKind.Weapon,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.WeaponRangeUpgradeTier, 1) ],
			EAbilityKind.Ram);

		Assert.Throws<ArgumentException>(() => new ShipInstance(
			baseline.Id,
			baseline.Spec,
			baseline.Loadout,
			baseline.CurrentHullPoints,
			baseline.CurrentShieldPoints,
			[ KeyValuePair.Create(new CoreSlot(ECoreKind.Weapon, mount.Kind), core) ]));
	}

	[Fact]
	public void CoreItem_RequiresModifierCountToMatchTier()
	{
		Assert.Throws<ArgumentException>(() => new CoreItem(
			"tier-two-core",
			ECoreKind.Shield,
			tier: 2,
			[ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30) ]));
		Assert.Throws<ArgumentOutOfRangeException>(() => new CoreItem(
			"full-reduction-core",
			ECoreKind.Shield,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.ShieldPercent, -100) ]));
	}

	[Fact]
	public void CoreItem_AcceptsAuthoredModifiersOutsideTheRollPool()
	{
		var core = new CoreItem(
			"authored-action-core",
			ECoreKind.Shield,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.ActionPoints, 1) ]);

		var ship = WithCore(ShipInstance.FromCatalog("fighter", EType.Fighter), new CoreSlot(ECoreKind.Shield), core);
		Assert.Equal(ship.Spec.Maneuverability.BaseActionPoints + 1, ship.CreateCombatConfiguration().Maneuverability.BaseActionPoints);
	}

	[Theory]
	[InlineData(10, ECoreModifierKind.ActionPoints)]
	[InlineData(11, ECoreModifierKind.ManeuverPoints)]
	public void RestoreCoreItem_PreservesExistingGeneratorModifierValues(
		int savedKind,
		ECoreModifierKind expectedKind)
	{
		var saved = new CoreItemPersistenceDto(
			"generator", ECoreKind.Generator, 1, null,
			[new CoreModifier((ECoreModifierKind)savedKind, 1)]);

		var core = SaveDtoMapper.RestoreCoreItem(saved);

		Assert.Equal(expectedKind, Assert.Single(core.Modifiers).Kind);
	}

	[Fact]
	public void RestoreCoreItem_RejectsRemovedGeneratorRangeModifier()
	{
		var saved = new CoreItemPersistenceDto(
			"generator", ECoreKind.Generator, 1, null,
			[new CoreModifier((ECoreModifierKind)9, 1)]);

		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreCoreItem(saved));
	}

	[Fact]
	public void CoreModifierCatalog_ListsRollableModifiersByCoreKind()
	{
		Assert.Equal(
			[
				ECoreModifierKind.AbilityDamageFlat,
				ECoreModifierKind.AbilityDamagePercent,
				ECoreModifierKind.AbilityHeatGainPercent,
				ECoreModifierKind.HeatGainPercent,
				ECoreModifierKind.WeaponDamagePercent,
				ECoreModifierKind.OverdriveDamagePercent,
				ECoreModifierKind.Initiative,
			],
			CoreModifierCatalog.RollableModifiersFor(ECoreKind.Weapon).Select(roll => roll.Kind));
		Assert.Equal(
			[
				ECoreModifierKind.ShieldFlatPoints,
				ECoreModifierKind.ShieldPercent,
				ECoreModifierKind.HullFlatPoints,
				ECoreModifierKind.HullPercent,
				ECoreModifierKind.HeatCapacityPercent,
				ECoreModifierKind.ShieldRegenerationPerTurn,
			],
			CoreModifierCatalog.RollableModifiersFor(ECoreKind.Shield).Select(roll => roll.Kind));
		Assert.Equal(
			[
				ECoreModifierKind.HullPercent,
				ECoreModifierKind.ShieldPercent,
				ECoreModifierKind.HeatCapacityPercent,
				ECoreModifierKind.OverdriveDamagePercent,
				ECoreModifierKind.WeaponDamagePercent,
				ECoreModifierKind.ActionPoints,
				ECoreModifierKind.ManeuverPoints,
				ECoreModifierKind.Initiative,
				ECoreModifierKind.ShieldRegenerationPerTurn,
				ECoreModifierKind.HeatGainPercent,
				ECoreModifierKind.MovementHeatGainPercent,
				ECoreModifierKind.ManeuverHeatGainPercent,
			],
			CoreModifierCatalog.RollableModifiersFor(ECoreKind.Generator).Select(roll => roll.Kind));
	}

	[Fact]
	public void HeatModifiers_StackPerMountAndMovementAndSurviveBattleSave()
	{
		var ship = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var lightning = ship.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.LightningCannon);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, lightning.Kind), new CoreItem(
			"weapon", ECoreKind.Weapon, 2,
			[
				new CoreModifier(ECoreModifierKind.AbilityHeatGainPercent, -20),
				new CoreModifier(ECoreModifierKind.HeatGainPercent, -20),
			], lightning.Kind));
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Generator), new CoreItem(
			"generator", ECoreKind.Generator, 3,
			[
				new CoreModifier(ECoreModifierKind.HeatGainPercent, 25),
				new CoreModifier(ECoreModifierKind.MovementHeatGainPercent, -50),
				new CoreModifier(ECoreModifierKind.ManeuverHeatGainPercent, 20),
			]));

		var state = State.FromShipInstance(ship, Coord.Zero);
		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(state));
		Assert.Equal(16m, restored.FindInstalled(lightning.Kind, lightning.MountedOn)!.Spec.HeatGenerated);
		Assert.Equal(0m, restored.FindInstalled(EAbilityKind.VoidBombLauncher)!.Spec.HeatGenerated);
		Assert.Equal(60, restored.FindInstalled(EAbilityKind.VoidBombLauncher)!.Spec.HeatCost);
		Assert.Equal(5m, restored.Maneuverability.HeatPerActionPoint);
		Assert.Equal(5.8m, restored.Maneuverability.HeatPerManeuverPoint);
		Assert.Equal(20m, ship.Loadout.InstalledAbilities.Single(a => a.Mount == lightning.Mount).Spec.HeatGenerated);
		Assert.Equal(5m, restored.Maneuverability.WithBudgets(1, 1).HeatPerActionPoint);
	}

	[Theory]
	[InlineData(ECoreModifierKind.HeatGainPercent)]
	[InlineData(ECoreModifierKind.AbilityHeatGainPercent)]
	[InlineData(ECoreModifierKind.MovementHeatGainPercent)]
	[InlineData(ECoreModifierKind.ManeuverHeatGainPercent)]
	public void HeatModifiers_RejectFullReduction(ECoreModifierKind kind)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new CoreItem(
			"invalid", ECoreKind.Generator, 1, [new CoreModifier(kind, -100)]));
	}

	[Fact]
	public void CoreModifierCatalog_AddsLightningRollsOnlyForMatchingWeapon()
	{
		var lightning = CoreModifierCatalog.RollableWeaponModifiersFor(EAbilityKind.LightningCannon).Select(roll => roll.Kind);
		var other = CoreModifierCatalog.RollableWeaponModifiersFor(EAbilityKind.VoidBombLauncher).Select(roll => roll.Kind);
		Assert.Contains(ECoreModifierKind.AbilityDamageFlat, lightning);
		Assert.Contains(ECoreModifierKind.LightningBeamRange, lightning);
		Assert.Contains(ECoreModifierKind.LightningChainCount, lightning);
		Assert.Contains(ECoreModifierKind.LightningChainRange, lightning);
		Assert.Contains(ECoreModifierKind.LightningChainFalloffReductionPercent, lightning);
		Assert.DoesNotContain(ECoreModifierKind.LightningBeamRange, other);
		Assert.DoesNotContain(ECoreModifierKind.LightningChainCount, other);
		Assert.DoesNotContain(ECoreModifierKind.LightningChainRange, other);
		Assert.DoesNotContain(ECoreModifierKind.LightningChainFalloffReductionPercent, other);
	}

	[Fact]
	public void CoreModifierCatalog_AddsVoidBombRollsOnlyForMatchingWeapon()
	{
		var launcher = CoreModifierCatalog.RollableWeaponModifiersFor(EAbilityKind.VoidBombLauncher).Select(roll => roll.Kind);
		var other = CoreModifierCatalog.RollableWeaponModifiersFor(EAbilityKind.LightningCannon).Select(roll => roll.Kind);
		foreach (var kind in new[]
		{
			ECoreModifierKind.VoidBombFuelTurns,
			ECoreModifierKind.VoidBombBlastRadius,
			ECoreModifierKind.VoidBombMovementActionPoints,
			ECoreModifierKind.VoidBombHeatCostReductionPercent,
		})
		{
			Assert.Contains(kind, launcher);
			Assert.DoesNotContain(kind, other);
		}
	}

	[Fact]
	public void CoreModifierCatalog_AddsSwarmRollsOnlyForMatchingWeapon()
	{
		var swarm = CoreModifierCatalog.RollableWeaponModifiersFor(EAbilityKind.ScrapDroneSwarm).Select(roll => roll.Kind);
		var other = CoreModifierCatalog.RollableWeaponModifiersFor(EAbilityKind.LightningCannon).Select(roll => roll.Kind);
		foreach (var kind in new[]
		{
			ECoreModifierKind.SwarmHealingPercent,
			ECoreModifierKind.SwarmBurstRange,
			ECoreModifierKind.SwarmUsesPerTurn,
		})
		{
			Assert.Contains(kind, swarm);
			Assert.DoesNotContain(kind, other);
		}
	}

	[Theory]
	[InlineData(EAbilityKind.Ram, ECoreModifierKind.RamRange)]
	[InlineData(EAbilityKind.Ram, ECoreModifierKind.RamUsesPerTurn)]
	[InlineData(EAbilityKind.HighVelocityRod, ECoreModifierKind.RodRange)]
	[InlineData(EAbilityKind.HighVelocityRod, ECoreModifierKind.RodHullBreachDamagePercent)]
	[InlineData(EAbilityKind.HighVelocityRod, ECoreModifierKind.RodUsesPerTurn)]
	[InlineData(EAbilityKind.RoadsWeDontNeedRoads, ECoreModifierKind.TeleportRange)]
	[InlineData(EAbilityKind.RoadsWeDontNeedRoads, ECoreModifierKind.TeleportHeatCostReductionPercent)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopRange)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopArea)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopDurationTicks)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopRecoilCells)]
	[InlineData(EAbilityKind.GoopGun, ECoreModifierKind.GoopHeatCostReductionPercent)]
	[InlineData(EAbilityKind.ProtectionDrone, ECoreModifierKind.ProtectionDroneDamageReductionPercent)]
	[InlineData(EAbilityKind.ProtectionDrone, ECoreModifierKind.ProtectionDroneDuration)]
	[InlineData(EAbilityKind.ProtectionDrone, ECoreModifierKind.ProtectionDroneHeatCostReductionPercent)]
	public void CoreModifierCatalog_AddsAbilityRollOnlyForMatchingWeapon(EAbilityKind ability, ECoreModifierKind kind)
	{
		Assert.Contains(CoreModifierCatalog.RollableWeaponModifiersFor(ability), roll => roll.Kind == kind);
		Assert.DoesNotContain(CoreModifierCatalog.RollableWeaponModifiersFor(EAbilityKind.LightningCannon), roll => roll.Kind == kind);
	}

	[Fact]
	public void ShipUpdates_PreserveMountedCores()
	{
		var baseline = ShipInstance.FromCatalog("miner", EType.RepurposedMiner);
		var spec = baseline.Spec;
		var loadout = baseline.Loadout;
		var installed = loadout.InstalledAbilities
			.Single(ability =>
				ability.Kind == EAbilityKind.ScrapDroneSwarm
				&& ability.MountedOn == ESpatialOrientation.Port);
		var core = new CoreItem(
			"drone-core",
			ECoreKind.Weapon,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1) ],
			EAbilityKind.ScrapDroneSwarm);
		var shields = loadout.BaseShieldPoints.Clone();
		shields[ESpatialOrientation.Forward] = 0;
		var ship = new ShipInstance(
			baseline.Id,
			spec,
			loadout,
			currentHullPoints: 1,
			shields,
			[ KeyValuePair.Create(new CoreSlot(ECoreKind.Weapon, installed.Kind), core) ]);

		Assert.True(ship.TryWithHullRepaired(out var updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithShieldsRecharged(out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithShieldsRechargedOnFace(ESpatialOrientation.Forward, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithUpgradedBaseShields(ESpatialOrientation.Forward, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithUpgradedBaseHull(out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithDamageUpgraded(installed.Mount, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithRangeUpgraded(installed.Mount, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithDamageUpgradeTier(installed.Mount, 1, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithRangeUpgradeTier(installed.Mount, 1, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithMaxHullUpgradeTier(1, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithMaxShieldUpgradeTier(ESpatialOrientation.Forward, 1, out updated));
		AssertCorePreserved(core, updated);
		Assert.True(ship.TryWithMaxShieldPoints(
			ESpatialOrientation.Forward,
			ship.Loadout.BaseShieldPoints[ESpatialOrientation.Forward] + 100,
			out updated));
		AssertCorePreserved(core, updated);
	}

	[Fact]
	public void InstallingAbility_PreservesMountedCores()
	{
		var spec = ShipCatalog.SpecFor(EType.Fighter);
		var loadout = ShipLoadout.Create(
			spec,
			spec.DefaultBaseHullPoints,
			spec.DefaultBaseShieldPoints,
			[ new InstalledAbility(EAbilityKind.LightningCannon, ESpatialOrientation.Forward) ]);
		var core = new CoreItem(
			"lightning-core",
			ECoreKind.Weapon,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1) ],
			EAbilityKind.LightningCannon);
		var ship = new ShipInstance(
			"fighter",
			spec,
			loadout,
			loadout.BaseHullPoints,
			loadout.BaseShieldPoints.Clone(),
			[
				KeyValuePair.Create(
					new CoreSlot(ECoreKind.Weapon, EAbilityKind.LightningCannon),
					core),
			]);
		var addedAbility = new InstalledAbility(EAbilityKind.VoidBombLauncher, ESpatialOrientation.Ventral);

		Assert.True(ship.TryWithInstalledAbility(addedAbility, out var updated));
		Assert.Equal(core.Id, Assert.Single(updated.MountedCores).Value.Id);
	}

	[Fact]
	public void FieldedShipDamage_PreservesMountedCores()
	{
		var baseline = ShipInstance.FromCatalog("miner", EType.RepurposedMiner);
		var installed = baseline.Loadout.InstalledAbilities
			.First(ability => ability.Kind == EAbilityKind.ScrapDroneSwarm);
		var core = new CoreItem(
			"drone-core",
			ECoreKind.Weapon,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1) ],
			EAbilityKind.ScrapDroneSwarm);
		var ship = WithCore(baseline, new CoreSlot(ECoreKind.Weapon, installed.Kind), core);

		var damaged = FieldedShipDamage.Apply(ship, 1);

		Assert.Equal(core.Id, Assert.Single(damaged.MountedCores).Value.Id);
	}

	[Fact]
	public void RestoreShip_RejectsInvalidMountedCoreSlotAsInvalidData()
	{
		var baseline = ShipInstance.FromCatalog("fighter", EType.Fighter);
		var core = new CoreItem(
			"shield-core",
			ECoreKind.Shield,
			tier: 1,
			[ new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30) ]);
		var ship = WithCore(baseline, new CoreSlot(ECoreKind.Shield), core);
		var dto = SaveDtoMapper.CaptureShip(ship);
		var mounted = Assert.Single(dto.MountedCores);
		var invalidDto = dto with
		{
			MountedCores =
			[
				mounted with
				{
					Slot = new CoreSlot(
						ECoreKind.Shield,
						baseline.Loadout.InstalledAbilities[0].Kind),
				},
			],
		};

		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreShip(invalidDto));
	}

	private static ShipInstance WithCore(ShipInstance ship, CoreSlot slot, CoreItem core) =>
		new(
			ship.Id,
			ship.Spec,
			ship.Loadout,
			ship.CurrentHullPoints,
			ship.CurrentShieldPoints,
			[ KeyValuePair.Create(slot, core) ]);

	private static void AssertCorePreserved(CoreItem core, ShipInstance ship) =>
		Assert.Equal(core.Id, Assert.Single(ship.MountedCores).Value.Id);
}
