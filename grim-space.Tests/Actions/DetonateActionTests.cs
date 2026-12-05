using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Battle.Units;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class DetonateActionTests
{
	private const string PlayerId = "player";

	[Fact]
	public void FuelBurnDecrementsFuel()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var fuelBefore = battle.Engine.World.StateOf(torpedoId).FuelRemaining;

		var sim = battle.Engine.CreateSimulation();
		Assert.True(sim.TryEnqueue(new FuelBurnAction(torpedoId)));
		Assert.Equal(fuelBefore - 1, sim.StateOf<ActorState>(torpedoId).FuelRemaining);
		Assert.Equal(fuelBefore, battle.Engine.World.StateOf(torpedoId).FuelRemaining);
	}

	[Fact]
	public void DetonateIllegalWhenFuelRemainsAndBlastEmpty()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		PlaceFarFromEveryone(battle, torpedoId);

		var sim = battle.Engine.CreateSimulation();
		Assert.False(sim.TryEnqueue(new DetonateAction(torpedoId)));
	}

	[Fact]
	public void DetonateIllegalWhenFuelRemainsAndOnlyAllyInBlast()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(PlayerId).Position = torpedoPos + new Coord(1, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = new Coord(0, 0, 0);

		var sim = battle.Engine.CreateSimulation();
		Assert.False(sim.TryEnqueue(new DetonateAction(torpedoId)));
	}

	[Fact]
	public void DetonateLegalWhenFuelExhausted()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		PlaceFarFromEveryone(battle, torpedoId);
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 0;

		var sim = battle.Engine.CreateSimulation();
		Assert.True(sim.TryEnqueue(new DetonateAction(torpedoId)));
		Assert.False(sim.StateOf<ActorState>(torpedoId).IsAlive);
	}

	[Fact]
	public void DetonateResolutionDamagesEveryUnitInBlastAndKillsTorpedo()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(PlayerId).Position = torpedoPos + new Coord(1, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + new Coord(0, 1, 0);

		var playerShieldsBefore = TotalShields(battle.Engine.World.StateOf(PlayerId));
		var enemyShieldsBefore = TotalShields(enemy.State);

		var sim = battle.Engine.CreateSimulation();
		Assert.True(sim.TryEnqueue(new DetonateAction(torpedoId)));

		Assert.True(UnitRegistry.For(sim.World).Contains(torpedoId));
		Assert.False(sim.StateOf<ActorState>(torpedoId).IsAlive);
		Assert.True(TotalShields(sim.StateOf<ActorState>(PlayerId)) < playerShieldsBefore
			|| sim.StateOf<ActorState>(PlayerId).CurrentHullPoints < battle.Engine.World.StateOf(PlayerId).CurrentHullPoints);
		Assert.True(TotalShields(sim.StateOf<ActorState>(enemy.State.Id)) < enemyShieldsBefore
			|| sim.StateOf<ActorState>(enemy.State.Id).CurrentHullPoints < enemy.State.CurrentHullPoints);
	}

	[Fact]
	public async Task AgentDetonatesWithoutMovingOrBurningFuelWhenFuelAlreadyZero()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		PlaceFarFromEveryone(battle, torpedoId);
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 0;
		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var actions = await BattleTestFixture.AwaitUnitActions(battle, torpedo);

		Assert.DoesNotContain(actions, action => action is MoveStepAction);
		Assert.DoesNotContain(actions, action => action is FuelBurnAction);
		Assert.Contains(actions, action => action is DetonateAction);
	}

	[Fact]
	public async Task AgentDetonatesImmediatelyWhenOpponentInBlast()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).CurrentActionPoints = 0;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + new Coord(1, 0, 0);
		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var actions = await BattleTestFixture.AwaitUnitActions(battle, torpedo);

		Assert.DoesNotContain(actions, action => action is MoveStepAction);
		Assert.DoesNotContain(actions, action => action is FuelBurnAction);
		Assert.Contains(actions, action => action is DetonateAction);
	}

	[Fact]
	public void ResolveTurnKillsTorpedoOnForcedDetonate()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		PlaceFarFromEveryone(battle, torpedoId);
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 0;
		BattleTestFixture.ResetPlayerPlanning(battle);
		var replay = BattleTestActions.CommitAndResolve(battle);

		Assert.Contains(replay.Actions, action => action is DetonateAction);
		Assert.True(UnitRegistry.For(battle.Engine.World).Contains(torpedoId));
		Assert.False(battle.Engine.World.StateOf(torpedoId).IsAlive);
	}

	[Fact]
	public void AsteroidBetweenBombAndEnemyPreventsDamage()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 4;
		var asteroidPos = torpedoPos + Coord.Forward * 2;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));

		var sim = battle.Engine.CreateSimulation();
		Assert.False(sim.TryEnqueue(new DetonateAction(torpedoId)));
	}

	[Fact]
	public void EnemyBeforeAsteroidStillTakesDetonationDamage()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 1;
		var asteroidPos = torpedoPos + Coord.Forward * 3;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));
		var durabilityBefore = TotalDurability(enemy.State);

		var sim = battle.Engine.CreateSimulation();
		Assert.True(sim.TryEnqueue(new DetonateAction(torpedoId)));

		Assert.True(TotalDurability(sim.StateOf<ActorState>(enemy.State.Id)) < durabilityBefore);
	}

	[Fact]
	public void OffAxisAsteroidDoesNotPreventDetonationDamage()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 2;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", torpedoPos + Coord.Forward * 2 + Coord.Up, grid, [torpedoPos + Coord.Forward * 2 + Coord.Up]));
		var durabilityBefore = TotalDurability(enemy.State);

		var sim = battle.Engine.CreateSimulation();
		Assert.True(sim.TryEnqueue(new DetonateAction(torpedoId)));

		Assert.True(TotalDurability(sim.StateOf<ActorState>(enemy.State.Id)) < durabilityBefore);
	}

	[Fact]
	public void DetonateIllegalWhenFuelRemainsAndEveryOpponentBlocked()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 2;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", torpedoPos + Coord.Forward * 1, grid, [torpedoPos + Coord.Forward * 1]));

		var sim = battle.Engine.CreateSimulation();
		Assert.False(sim.TryEnqueue(new DetonateAction(torpedoId)));
	}

	[Fact]
	public void ForcedDetonationRemainsLegalWhenEveryOpponentBlocked()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 0;
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 2;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", torpedoPos + Coord.Forward * 1, grid, [torpedoPos + Coord.Forward * 1]));
		var durabilityBefore = TotalDurability(enemy.State);

		var sim = battle.Engine.CreateSimulation();
		Assert.True(sim.TryEnqueue(new DetonateAction(torpedoId)));

		Assert.Equal(durabilityBefore, TotalDurability(sim.StateOf<ActorState>(enemy.State.Id)));
		Assert.False(sim.StateOf<ActorState>(torpedoId).IsAlive);
	}

	[Fact]
	public void AlliesBehindBlockersAreExcludedFromAffectedCells()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		var allyPos = torpedoPos + Coord.Forward * 4;
		battle.Engine.World.StateOf(PlayerId).Position = allyPos;
		var asteroidPos = torpedoPos + Coord.Forward * 2;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));
		var affected = DetonateDef.Instance.AffectedCells(battle.Engine.World, torpedoId, torpedoPos);

		Assert.DoesNotContain(allyPos, affected);
		Assert.DoesNotContain(asteroidPos, affected);
	}

	private static BattleOrchestrator BattleWithTorpedo(out string torpedoId)
	{
		var origin = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(origin, new Coord(0, 0, 0));
		StateMountTestKit.FundAbility(battle.Engine.World.StateOf(PlayerId), EAbilityKind.VoidBombLauncher);
		battle.Engine.Commit(VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral));
		var torpedo = Assert.Single(UnitRegistry.For(battle.Engine.World).All, unit => unit.State.Type == EType.VoidBomb);
		torpedoId = torpedo.State.Id;
		ExecutionAgent<BattleWorld, ActorRuntime>.Initialize(
			torpedo.ExecutionAgent,
			torpedoId,
			battle.Engine.CreateSimulation,
			battle.WriterFor(torpedoId));
		BattleTestFixture.ResetPlayerPlanning(battle);
		return battle;
	}

	private static void PlaceFarFromEveryone(BattleOrchestrator battle, string torpedoId)
	{
		battle.Engine.World.StateOf(torpedoId).Position = new Coord(10, 10, 10);
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(1, 1, 1);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = new Coord(0, 0, 0);
	}

	private static int TotalShields(GrimSpace.Battle.Units.State state)
	{
		var total = 0;
		foreach (var face in Enum.GetValues<ESpatialOrientation>())
			total += state.CurrentShieldPoints[face];
		return total;
	}

	private static int TotalDurability(GrimSpace.Battle.Units.State state) =>
		state.CurrentHullPoints + TotalShields(state);
}
