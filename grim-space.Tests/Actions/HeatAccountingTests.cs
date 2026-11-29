using System.Text.Json;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.PilotCapabilities;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Statuses;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Maneuvering;
using GrimSpace.World.Factions;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class HeatAccountingTests
{
	private const string PlayerId = "player";

	[Fact]
	public void MoveSpendAddsTenHeatPerAp()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);

		Assert.True(BattleTestApply.TryApplyOne(
			MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(HeatChangeEffect.PerApSpent, state.Heat);
		Assert.False(state.Overdrive);
	}

	[Fact]
	public void HeadingSpendAddsFiveHeatPerMp()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);

		Assert.True(BattleTestApply.TryApplyOne(
			HeadingDef.Instance.Bind(PlayerId, EHeadingTurn.YawRight),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(HeatChangeEffect.PerMpSpent, state.Heat);
	}

	[Fact]
	public void RollSpendAddsFiveHeatPerMp()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);

		Assert.True(BattleTestApply.TryApplyOne(
			RollDef.Instance.Bind(PlayerId, ERollDirection.Clockwise),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(HeatChangeEffect.PerMpSpent, state.Heat);
	}

	[Fact]
	public void AbilityUseAddsTwentyHeat()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		var mountedOn = state.FindInstalled(EAbilityKind.LightningCannon)!.MountedOn;

		Assert.True(BattleTestApply.TryApplyOne(
			LightningCannonDef.Instance.Bind(PlayerId, mountedOn),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(HeatChangeEffect.PerAbilityUse, state.Heat);
	}

	[Fact]
	public void MovementUsesEffectiveHeatCost()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.Maneuverability = state.Maneuverability.WithHeatCosts(20m, 5m);

		Assert.True(BattleTestApply.TryApplyOne(
			MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(HeatChangeEffect.PerApSpent * 2, state.Heat);
	}

	[Fact]
	public void CoreAndPilotHeatCostsAreFixedAtSpawnAndSurviveBattleSaves()
	{
		var ship = ShipInstance.FromCatalog(PlayerId, EType.Fighter);
		var mount = ship.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.LightningCannon).Mount;
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), new CoreItem(
			"weapon", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.AbilityHeatGainPercent, -20)], mount.Kind));
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Generator), new CoreItem(
			"generator", ECoreKind.Generator, 1,
			[new CoreModifier(ECoreModifierKind.MovementHeatGainPercent, -20)]));
		var pilot = new PilotBattleSnapshot("pilot",
			PilotCapabilityGrant.FromBackground("pilot", EPilotBackgroundId.PodRacer, BattlePilotCapabilities.Supports));
		var player = Factory.Create(new BattleSpawn
		{
			Ship = ship,
			Pilot = pilot,
			Team = ETeam.Player,
			Faction = EFaction.Player,
			Position = new Coord(5, 5, 5),
			ExecutionAgent = new UserExecutionAgent(),
		});
		using var battle = BattleTestFixture.BeginSimulation(player, BattleTestFixture.Enemy(Coord.Zero));
		var state = player.State;
		var abilityHeat = state.FindInstalled(mount.Kind, mount.Facet)!.Spec.HeatCost;
		Assert.Equal(13m, System.Math.Round(abilityHeat, MidpointRounding.AwayFromZero));
		Assert.Equal(6m, System.Math.Round(state.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
		Assert.Equal(16m, System.Math.Round(state.HeatProfile.PilotAbilityHeatCost, MidpointRounding.AwayFromZero));
		Assert.Equal(20m, ship.Loadout.InstalledAbilities.Single(a => a.Mount == mount).Spec.HeatCost);

		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(state));
		var registry = PersistenceRegistry.CreateDefault();
		var json = JsonSerializer.Serialize(SaveDtoMapper.CaptureBattleWorld(battle.Engine.World, registry), registry.Options);
		var worldDto = JsonSerializer.Deserialize<BattleWorldSaveDto>(json, registry.Options)!;
		var world = SaveDtoMapper.RestoreBattleWorld(worldDto, registry);
		foreach (var saved in new[] { restored, world.StateOf(PlayerId), state.Clone() })
		{
			Assert.Equal(abilityHeat, saved.FindInstalled(mount.Kind, mount.Facet)!.Spec.HeatCost);
			Assert.Equal(state.Maneuverability.HeatPerActionPoint, saved.Maneuverability.HeatPerActionPoint);
			Assert.Equal(state.HeatProfile.PilotAbilityHeatCost, saved.HeatProfile.PilotAbilityHeatCost);
		}
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var effect = Assert.IsType<HeatChangeEffect>(
			LightningCannonDef.Instance.Resolve(LightningCannonDef.Instance.Bind(PlayerId, mount.Facet), battle.Engine.World, runtime)[0]);
		effect.Apply(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(13, state.Heat);
		effect.Undo(battle.Engine.World, runtime, PlayerId);
		var pilotEffect = Assert.IsType<HeatChangeEffect>(
			ShieldsUpDef.Instance.Resolve(new ShieldsUpAction(PlayerId), battle.Engine.World, runtime)[0]);
		pilotEffect.Apply(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(16, state.Heat);
	}

	[Theory]
	[InlineData(EType.Gunship, EAbilityKind.LightningCannon, ESpatialOrientation.Port)]
	[InlineData(EType.RepurposedMiner, EAbilityKind.ScrapDroneSwarm, ESpatialOrientation.Port)]
	[InlineData(EType.Rogue, EAbilityKind.HighVelocityRod, ESpatialOrientation.Ventral)]
	public void MatchingMountsShareCoreModifiedHeat(EType chassis, EAbilityKind ability, ESpatialOrientation face)
	{
		var ship = ShipInstance.FromCatalog(PlayerId, chassis);
		var mount = new AbilityMount(ability, face);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), new CoreItem(
			"weapon", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.AbilityHeatGainPercent, -20)], ability));
		var state = GrimSpace.Battle.Units.State.FromShipInstance(ship, Coord.Zero);
		var mounts = state.Loadout.InstalledAbilities.Where(a => a.Kind == ability).ToArray();
		Assert.Equal(2, mounts.Length);
		Assert.All(mounts, mounted => Assert.Equal(16m, mounted.Spec.HeatCost));
	}

	[Fact]
	public void RestoreBattleUnit_RejectsDifferentHeatCostsForMatchingMounts()
	{
		var ship = ShipInstance.FromCatalog(PlayerId, EType.RepurposedMiner);
		var state = GrimSpace.Battle.Units.State.FromShipInstance(ship, Coord.Zero);
		var saved = SaveDtoMapper.CaptureBattleUnitState(state);
		var costs = saved.AbilityHeatCosts.Select(cost =>
			cost.Kind == EAbilityKind.ScrapDroneSwarm && cost.MountedOn == ESpatialOrientation.Port
				? cost with { HeatCost = cost.HeatCost + 1 }
				: cost).ToArray();

		Assert.Throws<InvalidDataException>(() =>
			SaveDtoMapper.RestoreBattleUnitState(saved with { AbilityHeatCosts = costs }));
	}

	[Fact]
	public void CrossingCapacitySetsOverdriveAndCapsHeat()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.Heat = 95;

		Assert.True(BattleTestApply.TryApplyOne(
			MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(100, state.Heat);
		Assert.True(state.Overdrive);
	}

	[Fact]
	public void OverheatBlocksHeatGainFromMovement()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.Heat = 100;
		state.Overheat = true;
		
		Assert.True(BattleTestApply.TryApplyOne(
			MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(100, state.Heat);
		Assert.False(state.Overdrive);
	}

	[Fact]
	public void NonParticipatingProfileGainsNoHeatFromMove()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.HeatProfile = HeatSpec.None;

		Assert.True(BattleTestApply.TryApplyOne(
			MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(0, state.Heat);
	}

	[Fact]
	public void ApDeltaPenaltyDoesNotGenerateHeat()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.CurrentActionPoints = 4;

		Assert.True(BattleTestApply.TryApplyOne(
			ApDeltaDef.Instance.Bind(PlayerId, -2),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(2, state.CurrentActionPoints);
		Assert.Equal(0, state.Heat);
	}
}
