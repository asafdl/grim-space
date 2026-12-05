using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Math.Grid;
using GrimSpace.Tests.Actions;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Ai;

[BattleTestSuite]
public sealed class VoidBombScoringTests
{
	private const string PlayerId = "player";

	[Fact]
	public void Plan_ClosesOnOpponentAhead()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 3);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = new Coord(5, 5, 9);

		var startDistance = torpedoPos.ManhattanDistanceTo(enemy.State.Position);
		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var agent = (VoidBombExecutionAgent)torpedo.ExecutionAgent;
		var session = battle.Engine.CreateSimulation();
		agent.Plan(torpedo, session);

		var endDistance = session.StateOf<ActorState>(torpedoId).Position
			.ManhattanDistanceTo(enemy.State.Position);
		Assert.True(endDistance < startDistance);
	}

	[Fact]
	public void Plan_EntersBlastAndDetonatesWhenFuelExpires()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 1;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * (CatalogExpectations.DefaultVoidBombLauncher().BlastRadius + 1);

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var agent = (VoidBombExecutionAgent)torpedo.ExecutionAgent;
		var session = battle.Engine.CreateSimulation();
		var actions = agent.Plan(torpedo, session);

		Assert.Contains(actions, action => action is DetonateAction);
		Assert.True(
			session.StateOf<ActorState>(torpedoId).Position.ManhattanDistanceTo(enemy.State.Position)
			<= CatalogExpectations.DefaultVoidBombLauncher().BlastRadius);
		Assert.False(session.StateOf<ActorState>(torpedoId).IsAlive);
	}

	[Fact]
	public void Plan_DetonatesWithoutMovingWhenOpponentAlreadyInBlast()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + new Coord(1, 0, 0);

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var agent = (VoidBombExecutionAgent)torpedo.ExecutionAgent;
		var session = battle.Engine.CreateSimulation();
		var actions = agent.Plan(torpedo, session);

		Assert.DoesNotContain(actions, action => action is MoveStepAction);
		Assert.DoesNotContain(actions, action => action is FuelBurnAction);
		Assert.Contains(actions, action => action is DetonateAction);
	}

	[Fact]
	public void Plan_DetonatesOnBehindOpponentWhenOnlyReachableThreat()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * -2;

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var agent = (VoidBombExecutionAgent)torpedo.ExecutionAgent;
		var session = battle.Engine.CreateSimulation();
		var actions = agent.Plan(torpedo, session);

		Assert.DoesNotContain(actions, action => action is MoveStepAction);
		Assert.DoesNotContain(actions, action => action is FuelBurnAction);
		Assert.Contains(actions, action => action is DetonateAction);
	}

	[Fact]
	public void Plan_DetonatesOnBehindOpponentInsteadOfChasingAhead()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);

		var ahead = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		ahead.State.Position = torpedoPos + Coord.Forward * 6;

		var behind = Factory.Create(
			ShipInstance.FromCatalog("behind", EType.Carrier),
			ETeam.Enemy,
			torpedoPos + Coord.Forward * -2,
			new AiController());
		UnitRegistry.For(battle.Engine.World).Add(behind);

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var agent = (VoidBombExecutionAgent)torpedo.ExecutionAgent;
		var session = battle.Engine.CreateSimulation();
		var actions = agent.Plan(torpedo, session);

		Assert.DoesNotContain(actions, action => action is MoveStepAction);
		Assert.Contains(actions, action => action is DetonateAction);
		Assert.False(session.StateOf<ActorState>(torpedoId).IsAlive);
	}

	[Fact]
	public void Plan_PrefersCleanDetonationOverEarlierCollateralShot()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).Dorsal = Coord.Up;
		battle.Engine.World.StateOf(torpedoId).Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;

		var ally = battle.Engine.World.StateOf(PlayerId);
		ally.Position = new Coord(1, 5, 6);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = new Coord(5, 5, 10);

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var session = battle.Engine.CreateSimulation();
		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent).Plan(torpedo, session);
		var detonationPosition = session.StateOf<ActorState>(torpedoId).Position;

		Assert.Contains(actions, action => action is DetonateAction);
		Assert.True(detonationPosition.ManhattanDistanceTo(enemy.State.Position) <= CatalogExpectations.DefaultVoidBombLauncher().BlastRadius);
		Assert.True(detonationPosition.ManhattanDistanceTo(ally.Position) > CatalogExpectations.DefaultVoidBombLauncher().BlastRadius);
	}

	[Fact]
	public void Plan_PrefersCleanDetonationOverImmediateCollateral()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(4, 4, 5);

		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 4;

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var agent = (VoidBombExecutionAgent)torpedo.ExecutionAgent;
		var session = battle.Engine.CreateSimulation();
		agent.Plan(torpedo, session);

		var end = session.StateOf<ActorState>(torpedoId).Position;
		var playerPos = session.StateOf<ActorState>(PlayerId).Position;
		Assert.True(end.Z > torpedoPos.Z);
		Assert.True(end.ManhattanDistanceTo(playerPos) > CatalogExpectations.DefaultVoidBombLauncher().BlastRadius);
	}

	[Fact]
	public void Plan_PrefersDetonateOverChargingPastOpponent()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).Dorsal = Coord.Up;
		battle.Engine.World.StateOf(torpedoId).Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 2;

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var agent = (VoidBombExecutionAgent)torpedo.ExecutionAgent;
		var session = battle.Engine.CreateSimulation();
		var actions = agent.Plan(torpedo, session);

		Assert.Contains(actions, action => action is DetonateAction);
		Assert.True(
			session.StateOf<ActorState>(torpedoId).Position.ManhattanDistanceTo(enemy.State.Position)
			<= CatalogExpectations.DefaultVoidBombLauncher().BlastRadius);
		Assert.True(session.StateOf<ActorState>(torpedoId).Position.Z <= torpedoPos.Z + 1);
	}

	[Fact]
	public void Plan_PrefersFourForwardStepsWithoutReachableTarget()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		var state = battle.Engine.World.StateOf(torpedoId);
		state.Position = torpedoPos;
		state.Fore = Coord.Forward;
		state.Dorsal = Coord.Up;
		state.Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos - Coord.Forward * 5;

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent)
			.Plan(torpedo, battle.Engine.CreateSimulation());
		var moves = actions.OfType<VoidBombMoveStepAction>().ToList();

		Assert.Equal(CatalogExpectations.DefaultVoidBombLauncher().MovementActionPoints, moves.Count);
		Assert.All(moves, move => Assert.Equal(ESpatialOrientation.Forward, move.Direction));
	}

	[Fact]
	public void Plan_PreservesQueuedMovementAndReturnsOnlyNewActions()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		torpedo.State.Position = new Coord(5, 5, 5);
		torpedo.State.Fore = Coord.Forward;
		torpedo.State.Dorsal = Coord.Up;
		torpedo.State.Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		battle.Engine.World.StateOf(PlayerId).Position = Coord.Zero;
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = new Coord(5, 5, 0);
		var session = battle.Engine.CreateSimulation();
		var queuedMove = new VoidBombMoveStepAction(torpedoId, ESpatialOrientation.Starboard);
		Assert.True(session.TryEnqueue(queuedMove));
		var prefix = session.Actions.ToArray();
		var remainingAp = session.World.StateOf(torpedoId).CurrentActionPoints;

		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent).Plan(torpedo, session);

		Assert.Equal(prefix, session.Actions.Take(prefix.Length));
		Assert.Equal(actions, session.Actions.Skip(prefix.Length));
		var moves = actions.OfType<VoidBombMoveStepAction>().ToArray();
		Assert.Equal(remainingAp, moves.Length);
		Assert.All(moves, move => Assert.Equal(ESpatialOrientation.Forward, move.Direction));
		Assert.Contains(actions, action => action is FuelBurnAction);
	}

	[Fact]
	public void Plan_UsesLateralMovementToReachBlastRange()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		var state = battle.Engine.World.StateOf(torpedoId);
		state.Position = torpedoPos;
		state.Fore = Coord.Forward;
		state.Dorsal = Coord.Up;
		state.Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + state.Starboard * (CatalogExpectations.DefaultVoidBombLauncher().BlastRadius + 1);

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent)
			.Plan(torpedo, battle.Engine.CreateSimulation());

		Assert.Contains(
			actions,
			action => action is VoidBombMoveStepAction
			{
				Direction: ESpatialOrientation.Starboard
			});
		Assert.Contains(actions, action => action is DetonateAction);
	}

	[Fact]
	public void Plan_DoesNotTreatFullyShieldedOpponentAsImmediateCleanDetonation()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 2;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", torpedoPos + Coord.Forward, grid, [torpedoPos + Coord.Forward]));

		Assert.False(DetonateDef.HasOpponentInBlast(battle.Engine.World, torpedoId, torpedoPos));

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent)
			.Plan(torpedo, battle.Engine.CreateSimulation());

		Assert.False(actions.Count > 0 && actions[0] is DetonateAction);
		var detonateIndex = actions.ToList().FindIndex(action => action is DetonateAction);
		if (detonateIndex >= 0)
			Assert.True(actions.Take(detonateIndex).Any(action => action is VoidBombMoveStepAction));
	}

	[Fact]
	public void Plan_CollateralPenaltyIgnoresAllyShieldedByAsteroid()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).Dorsal = Coord.Up;
		battle.Engine.World.StateOf(torpedoId).Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = torpedoPos + Coord.Forward * 4;
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + Coord.Forward * 2;
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", torpedoPos + Coord.Forward * 3, grid, [torpedoPos + Coord.Forward * 3]));

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent)
			.Plan(torpedo, battle.Engine.CreateSimulation());

		Assert.Contains(actions, action => action is DetonateAction);
	}

	[Fact]
	public void Plan_UnblockedTargetPreservesDetonationBehavior()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
		battle.Engine.World.StateOf(torpedoId).Fore = Coord.Forward;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = CatalogExpectations.DefaultVoidBombLauncher().FuelTurns;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);
		var enemy = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		enemy.State.Position = torpedoPos + new Coord(1, 0, 0);

		var torpedo = UnitRegistry.For(battle.Engine.World).UnitOf(torpedoId);
		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent)
			.Plan(torpedo, battle.Engine.CreateSimulation());

		Assert.DoesNotContain(actions, action => action is MoveStepAction);
		Assert.Contains(actions, action => action is DetonateAction);
	}

	private static BattleOrchestrator BattleWithTorpedo(out string torpedoId)
	{
		var origin = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(origin, new Coord(0, 0, 0));
		StateMountTestKit.GrantHeat(
			battle.Engine.World.StateOf(PlayerId),
			CatalogExpectations.DefaultVoidBombLauncherSpec().HeatCost);
		battle.Engine.Commit(VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral));
		var torpedo = Assert.Single(UnitRegistry.For(battle.Engine.World).All, unit => unit.State.Type == EType.VoidBomb);
		torpedoId = torpedo.State.Id;
		return battle;
	}
}
