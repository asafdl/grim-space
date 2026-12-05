using System.Text.Json;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.PilotCapabilities;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Runtime;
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
		var abilityHeat = state.FindInstalled(mount.Kind, mount.Facet)!.Spec.HeatGenerated;
		Assert.Equal(19m, System.Math.Round(abilityHeat, MidpointRounding.AwayFromZero));
		Assert.Equal(10m, System.Math.Round(state.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
		Assert.Equal(24m, System.Math.Round(state.HeatProfile.PilotAbilityHeatCost, MidpointRounding.AwayFromZero));
		Assert.Equal(20m, ship.Loadout.InstalledAbilities.Single(a => a.Mount == mount).Spec.HeatGenerated);

		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(state));
		var registry = PersistenceRegistry.CreateDefault();
		var json = JsonSerializer.Serialize(SaveDtoMapper.CaptureBattleWorld(battle.Engine.World, registry), registry.Options);
		var worldDto = JsonSerializer.Deserialize<BattleWorldSaveDto>(json, registry.Options)!;
		var world = SaveDtoMapper.RestoreBattleWorld(worldDto, registry);
		foreach (var saved in new[] { restored, world.StateOf(PlayerId), state.Clone() })
		{
			Assert.Equal(abilityHeat, saved.FindInstalled(mount.Kind, mount.Facet)!.Spec.HeatGenerated);
			Assert.Equal(state.Maneuverability.HeatPerActionPoint, saved.Maneuverability.HeatPerActionPoint);
			Assert.Equal(state.HeatProfile.PilotAbilityHeatCost, saved.HeatProfile.PilotAbilityHeatCost);
		}
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var effect = Assert.IsType<HeatChangeEffect>(
			LightningCannonDef.Instance.Resolve(LightningCannonDef.Instance.Bind(PlayerId, mount.Facet), battle.Engine.World, runtime)[0]);
		effect.Apply(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(19, state.Heat);
		effect.Undo(battle.Engine.World, runtime, PlayerId);
		var pilotEffect = Assert.IsType<HeatChangeEffect>(
			ShieldsUpDef.Instance.Resolve(new ShieldsUpAction(PlayerId), battle.Engine.World, runtime)[0]);
		pilotEffect.Apply(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(24, state.Heat);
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
		Assert.All(mounts, mounted => Assert.Equal(16m, mounted.Spec.HeatGenerated));
	}

	[Fact]
	public void RestoreBattleUnit_RejectsDifferentHeatCostsForMatchingMounts()
	{
		var ship = ShipInstance.FromCatalog(PlayerId, EType.RepurposedMiner);
		var state = GrimSpace.Battle.Units.State.FromShipInstance(ship, Coord.Zero);
		var saved = SaveDtoMapper.CaptureBattleUnitState(state);
		var costs = saved.AbilityHeatCosts.Select(cost =>
			cost.Kind == EAbilityKind.ScrapDroneSwarm && cost.MountedOn == ESpatialOrientation.Port
				? cost with { HeatGenerated = cost.HeatGenerated + 1 }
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
		state.Heat = 0;
		state.Overheat = true;
		
		Assert.True(BattleTestApply.TryApplyOne(
			MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId));

		Assert.Equal(0, state.Heat);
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

	[Fact]
	public void SecondaryAvailabilityTracksHeatSpendPreviewAndUndo()
	{
		var player = Factory.Create(
			ShipInstance.FromCatalog(PlayerId, EType.IndustrialGooper),
			ETeam.Player,
			new Coord(5, 5, 5),
			new UserExecutionAgent());
		using var battle = BattleTestFixture.BeginSimulation(
			player,
			BattleTestFixture.Enemy(new Coord(5, 5, 11)),
			BattleTestFixture.Grid(size: 30));
		var sim = battle.PlayerAgent.Sim;
		var state = sim.World.StateOf(PlayerId);
		var goop = state.FindInstalled(EAbilityKind.GoopGun)!;
		var cost = goop.Spec.HeatCost;
		StateMountTestKit.GrantHeat(state, cost - HeatChangeEffect.PerApSpent);
		Assert.Equal(0, UnitDisplayState.Capture(state, ActorRuntime.From(null)).ReadyMounts(EAbilityKind.GoopGun));

		var generate = new MoveStepAction(PlayerId);
		var preview = sim.Peek(generate)!.Value.World.StateOf(PlayerId);
		Assert.True(preview.Heat >= cost);
		Assert.Equal(1, UnitDisplayState.Capture(preview, ActorRuntime.From(null)).ReadyMounts(EAbilityKind.GoopGun));
		Assert.Equal(0, UnitDisplayState.Capture(state, ActorRuntime.From(null)).ReadyMounts(EAbilityKind.GoopGun));

		Assert.True(sim.TryEnqueue(true, generate));
		Assert.Equal(1, UnitDisplayState.Capture(sim.World.StateOf(PlayerId), ActorRuntime.From(null))
			.ReadyMounts(EAbilityKind.GoopGun));

		Assert.True(sim.TryEnqueue(true, GoopGunDef.Instance.Bind(PlayerId, goop.MountedOn)));
		Assert.Equal(0, UnitDisplayState.Capture(sim.World.StateOf(PlayerId), ActorRuntime.From(null))
			.ReadyMounts(EAbilityKind.GoopGun));

		Assert.True(battle.PlayerAgent.Undo());
		Assert.Equal(1, UnitDisplayState.Capture(sim.World.StateOf(PlayerId), ActorRuntime.From(null))
			.ReadyMounts(EAbilityKind.GoopGun));
	}

	[Fact]
	public void OverdriveCoolingPreviewClearsBonusAndSecondaryGate()
	{
		var player = Factory.Create(
			ShipInstance.FromCatalog(PlayerId, EType.IndustrialGooper),
			ETeam.Player,
			new Coord(5, 5, 5),
			new UserExecutionAgent());
		using var battle = BattleTestFixture.BeginSimulation(
			player,
			BattleTestFixture.Enemy(new Coord(5, 5, 11)));
		var state = battle.Engine.World.StateOf(PlayerId);
		var capacity = state.HeatProfile.EffectiveCapacity;
		state.Heat = capacity;
		state.Overdrive = true;
		battle.Engine.World.Timeline.Schedule(1, new EnterOverheatAction(PlayerId));
		Assert.Equal(0, UnitDisplayState.Capture(state, ActorRuntime.From(null)).ReadyMounts(EAbilityKind.GoopGun));

		var cooling = new HeatChangeEffect(-10);
		cooling.Apply(battle.Engine.World, battle.Engine.ActorRuntimes.For(PlayerId), PlayerId);

		Assert.False(state.Overdrive);
		Assert.Equal(capacity - 10, state.Heat);
		Assert.False(battle.Engine.World.Timeline.ContainsPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));
		Assert.True(UnitDisplayState.Capture(state, ActorRuntime.From(null)).ReadyMounts(EAbilityKind.GoopGun) > 0);
	}

	[Fact]
	public void DisplayAndSaveRoundTripPendingHeatRefund()
	{
		var state = Factory.Create(
			ShipInstance.FromCatalog(PlayerId, EType.Rogue),
			ETeam.Player,
			Coord.Zero,
			new UserExecutionAgent()).State;
		var mount = state.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		state.MountRuntimeFor(mount).PendingHeatRefund = 70;
		StateMountTestKit.GrantHeat(state, 10);

		var display = UnitDisplayState.Capture(state, ActorRuntime.From(null));
		var fromDisplay = display.ToState();
		Assert.Equal(70, fromDisplay.PendingHeatRefund(mount));
		Assert.Equal(10, fromDisplay.Heat);

		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(state));
		Assert.Equal(70, restored.PendingHeatRefund(mount));
		Assert.Equal(10, restored.Heat);
	}

	[Fact]
	public void RestoreBattleUnit_RejectsMutuallyExclusiveHeatPhases()
	{
		var state = BattleTestFixture.Player(Coord.Zero).State;
		state.Heat = state.HeatProfile.EffectiveCapacity;
		state.Overdrive = true;
		var saved = SaveDtoMapper.CaptureBattleUnitState(state);

		Assert.Throws<InvalidDataException>(() =>
			SaveDtoMapper.RestoreBattleUnitState(saved with { Overheat = true, Heat = 0 }));
	}

	[Fact]
	public void RestoreBattleUnit_RejectsPendingRefundOnIneligibleMount()
	{
		var state = BattleTestFixture.Player(Coord.Zero).State;
		var mount = state.FindInstalled(EAbilityKind.LightningCannon)!.Mount;
		var saved = SaveDtoMapper.CaptureBattleUnitState(state);
		var runtime = saved.MountRuntime
			.Select(entry => entry.Kind == mount.Kind && entry.MountedOn == mount.Facet
				? entry with { PendingHeatRefund = 5 }
				: entry)
			.ToArray();

		Assert.Throws<InvalidDataException>(() =>
			SaveDtoMapper.RestoreBattleUnitState(saved with { MountRuntime = runtime }));
	}
}
