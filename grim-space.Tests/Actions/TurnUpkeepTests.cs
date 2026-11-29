using GrimSpace.Battle;
using GrimSpace.Battle.World;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.Effects;
using GrimSpace.Core.Actions;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Tests.Movement;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class TurnUpkeepTests
{
	private const string PlayerId = "player";

	[Fact]
	public void TurnUpkeepActionRefillsResourcesAndScrapDroneSwarm()
	{
		var player = BattleTestFixture.Player(new Coord(5, 5, 5));
		player.State.CurrentActionPoints = 0;
		player.State.CurrentManeuverPoints = 0;
		StateMountTestKit.SetUsesRemaining(player.State, GrimSpace.Units.Loadouts.Abilities.EAbilityKind.ScrapDroneSwarm, 0);
		StateMountTestKit.SetUsesRemaining(player.State, GrimSpace.Units.Loadouts.Abilities.EAbilityKind.LightningCannon, 0);

		ApplyTurnUpkeep(player);

		Assert.Equal(MovementExpectations.FighterApPerTurn, player.State.CurrentActionPoints);
		Assert.Equal(3, player.State.CurrentManeuverPoints);
		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.Fighter, EAbilityKind.ScrapDroneSwarm), StateMountTestKit.UsesRemaining(player.State, EAbilityKind.ScrapDroneSwarm));
		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.Fighter, EAbilityKind.LightningCannon), StateMountTestKit.UsesRemaining(player.State, EAbilityKind.LightningCannon));
	}

	[Fact]
	public void ResolveTurnRunsTurnUpkeepOnTimeline()
	{
		var battle = TurnOrchestrationTests.CreateOrchestrator(new Coord(5, 5, 5), new Coord(0, 0, 0));
		var playerState = battle.Engine.World.StateOf(battle.PlayerId);
		playerState.CurrentActionPoints = 0;
		playerState.CurrentManeuverPoints = 0;
		StateMountTestKit.SetUsesRemaining(playerState, GrimSpace.Units.Loadouts.Abilities.EAbilityKind.ScrapDroneSwarm, 0);
		StateMountTestKit.SetUsesRemaining(playerState, GrimSpace.Units.Loadouts.Abilities.EAbilityKind.LightningCannon, 0);

		BattleTestActions.CommitAndResolve(battle);

		Assert.Equal(MovementExpectations.FighterApPerTurn, playerState.CurrentActionPoints);
		Assert.Equal(3, playerState.CurrentManeuverPoints);
		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.Fighter, EAbilityKind.ScrapDroneSwarm), StateMountTestKit.UsesRemaining(playerState, EAbilityKind.ScrapDroneSwarm));
		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.Fighter, EAbilityKind.LightningCannon), StateMountTestKit.UsesRemaining(playerState, EAbilityKind.LightningCannon));
	}

	[Fact]
	public void TurnUpkeepUndoRestoresBothResourcePools()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.CurrentActionPoints = 1;
		state.CurrentManeuverPoints = 0;
		var effect = new TurnUpkeepEffect();
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);

		effect.Apply(battle.Engine.World, runtime, PlayerId);
		effect.Undo(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(1, state.CurrentActionPoints);
		Assert.Equal(0, state.CurrentManeuverPoints);
	}

	[Fact]
	public void ShieldRegeneration_CombinesCoresCapsEachFaceAndSurvivesUndoReplayAndSave()
	{
		var ship = ShipInstance.FromCatalog(PlayerId, EType.Fighter);
		var shield = new CoreItem("shield", ECoreKind.Shield, 1,
			[new CoreModifier(ECoreModifierKind.ShieldRegenerationPerTurn, 10)]);
		var generator = new CoreItem("generator", ECoreKind.Generator, 1,
			[new CoreModifier(ECoreModifierKind.ShieldRegenerationPerTurn, 5)]);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Shield), shield)
			.WithCoreAtSlot(new CoreSlot(ECoreKind.Generator), generator);
		ship.CurrentShieldPoints[ESpatialOrientation.Forward] -= 3;
		ship.CurrentShieldPoints[ESpatialOrientation.Starboard] = 0;
		var player = GrimSpace.Battle.Units.Factory.Create(
			ship, ETeam.Player, new Coord(5, 5, 5), new UserExecutionAgent());
		using var battle = BattleTestFixture.BeginSimulation(player, BattleTestFixture.Enemy(Coord.Zero));
		var state = player.State;
		var max = state.Loadout.BaseShieldPoints[ESpatialOrientation.Forward];
		var before = state.CurrentShieldPoints.Clone();
		var replay = new ReplayState(new Dictionary<string, GrimSpace.Battle.Units.State> { [PlayerId] = state });
		var effect = new TurnUpkeepEffect();
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		Assert.Equal(15, state.ShieldRegenerationPerTurn);
		Assert.Equal(15, UnitDisplayState.Capture(state, runtime).ToState().ShieldRegenerationPerTurn);
		var records = effect.Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(max, state.CurrentShieldPoints[ESpatialOrientation.Forward]);
		Assert.Equal(15, state.CurrentShieldPoints[ESpatialOrientation.Starboard]);
		Assert.Equal(0, state.CurrentShieldPoints[ESpatialOrientation.Retro]);
		Assert.Equal(before[ESpatialOrientation.Port], state.CurrentShieldPoints[ESpatialOrientation.Port]);
		replay.ApplyShields(Assert.Single(records.OfType<Record<ShieldsChangedFacts>>()).Value);
		Assert.True(state.CurrentShieldPoints.Matches(replay.StateOf(PlayerId).CurrentShieldPoints));
		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(state));
		Assert.Equal(15, restored.ShieldRegenerationPerTurn);
		var registry = PersistenceRegistry.CreateDefault();
		var restoredWorld = SaveDtoMapper.RestoreBattleWorld(
			SaveDtoMapper.CaptureBattleWorld(battle.Engine.World, registry), registry);
		Assert.Equal(15, restoredWorld.StateOf(PlayerId).ShieldRegenerationPerTurn);

		effect.Undo(battle.Engine.World, runtime, PlayerId);
		Assert.True(before.Matches(state.CurrentShieldPoints));
	}

	[Fact]
	public void ShieldRegeneration_DoesNotChangeDestroyedShips()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.ShieldRegenerationPerTurn = 10;
		state.CurrentHullPoints = 0;
		state.CurrentShieldPoints.Fill(0);

		var records = new TurnUpkeepEffect().Apply(battle.Engine.World, battle.Engine.ActorRuntimes.For(PlayerId), PlayerId);

		Assert.Equal(0, state.CurrentShieldPoints.MaxOnAnyFace);
		Assert.DoesNotContain(records, record => record is Record<ShieldsChangedFacts>);
	}

	[Fact]
	public void ShieldRegeneration_RejectsNegativeSavedAmount()
	{
		var state = BattleTestFixture.Player(Coord.Zero).State;
		var saved = SaveDtoMapper.CaptureBattleUnitState(state) with { ShieldRegenerationPerTurn = -1 };

		Assert.Throws<ArgumentOutOfRangeException>(() => SaveDtoMapper.RestoreBattleUnitState(saved));
	}

	[Fact]
	public void ManeuverPointChangeUndoRestoresPreviousValue()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		var effect = new MpChangeEffect(-2);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);

		effect.Apply(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(1, state.CurrentManeuverPoints);

		effect.Undo(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(3, state.CurrentManeuverPoints);
	}

	private static void ApplyTurnUpkeep(GrimSpace.Battle.Units.Unit unit)
	{
		var enemy = BattleTestFixture.Enemy(new Coord(0, 0, 0));
		var nonUnits = new Dictionary<string, NonUnit>();
		var engagedShipIds = new HashSet<string>(StringComparer.Ordinal) { unit.State.Id, enemy.State.Id };
		var board = BattleWorld.FromLive(
			[unit, enemy],
			nonUnits,
			BattleTestFixture.Grid(),
			new HashSet<Coord>(),
			"test-battle",
			GrimSpace.Battle.Objectives.EObjective.EliminateOpponents,
			engagedShipIds);
		var runtime = new ActorRuntime();
		BattleTestApply.TryApplyOne(
			new TurnUpkeepAction(unit.State.Id),
			board,
			runtime,
			unit.State.Id);
	}
}
