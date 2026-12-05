using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Tests.Actions;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Ai;

[BattleTestSuite]
public sealed class VoidBombTargetSelectionTests
{
	private const string PlayerId = "player";

	[Fact]
	public void Classify_InTrajectoryBeatsFutureAndUnreachable()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		FaceForward(battle, torpedoId);
		var start = new Coord(5, 5, 10);
		battle.Engine.World.StateOf(torpedoId).Position = start;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 1;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);

		var envelope = VoidBombReachEnvelope.Build(battle.Engine.CreateSimulation(), torpedoId);

		Assert.Equal(EVoidBombTargetClass.InTrajectory, envelope.Classify(start + Coord.Forward * 2));
		Assert.Equal(EVoidBombTargetClass.Unreachable, envelope.Classify(new Coord(5, 5, 0)));
	}

	[Fact]
	public void BestReachableOpponent_PrefersInTrajectoryOverFuture()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		FaceForward(battle, torpedoId);
		var start = new Coord(5, 5, 1);
		battle.Engine.World.StateOf(torpedoId).Position = start;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 3;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);

		var inTrajectory = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		inTrajectory.State.Position = start + Coord.Forward * 2;

		var future = Factory.Create(
			ShipInstance.FromCatalog("future", EType.Carrier),
			ETeam.Enemy,
			start + Coord.Forward * 10,
			new AiController());
		UnitRegistry.For(battle.Engine.World).Add(future);

		var session = battle.Engine.CreateSimulation();
		var envelope = VoidBombReachEnvelope.Build(session, torpedoId);
		Assert.Equal(EVoidBombTargetClass.InTrajectory, envelope.Classify(inTrajectory.State.Position));
		Assert.Equal(EVoidBombTargetClass.Future, envelope.Classify(future.State.Position));

		var chosen = VoidBombSearchInput.BestReachableOpponent(session, torpedoId);
		Assert.NotNull(chosen);
		Assert.Equal(inTrajectory.State.Id, chosen.State.Id);
	}

	[Fact]
	public void BestReachableOpponent_IgnoresUnreachableBehind()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		FaceForward(battle, torpedoId);
		var start = new Coord(5, 5, 10);
		battle.Engine.World.StateOf(torpedoId).Position = start;
		battle.Engine.World.StateOf(torpedoId).FuelRemaining = 1;
		battle.Engine.World.StateOf(PlayerId).Position = new Coord(0, 0, 0);

		var ahead = UnitRegistry.For(battle.Engine.World).All.First(unit => unit.Team == ETeam.Enemy);
		ahead.State.Position = start + Coord.Forward * 2;

		var behind = Factory.Create(
			ShipInstance.FromCatalog("behind", EType.Carrier),
			ETeam.Enemy,
			new Coord(5, 5, 0),
			new AiController());
		UnitRegistry.For(battle.Engine.World).Add(behind);

		var chosen = VoidBombSearchInput.BestReachableOpponent(battle.Engine.CreateSimulation(), torpedoId);
		Assert.NotNull(chosen);
		Assert.Equal(ahead.State.Id, chosen.State.Id);
	}

	[Fact]
	public void Plan_DetonatesOnOpponentAlreadyInBlastEvenWhenAheadTargetExists()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		FaceForward(battle, torpedoId);
		var torpedoPos = new Coord(5, 5, 5);
		battle.Engine.World.StateOf(torpedoId).Position = torpedoPos;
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
		var session = battle.Engine.CreateSimulation();
		var actions = ((VoidBombExecutionAgent)torpedo.ExecutionAgent).Plan(torpedo, session);

		Assert.DoesNotContain(actions, action => action is MoveStepAction);
		Assert.DoesNotContain(actions, action => action is FuelBurnAction);
		Assert.Contains(actions, action => action is DetonateAction);
	}

	private static void FaceForward(Battle.BattleOrchestrator battle, string torpedoId)
	{
		var state = battle.Engine.World.StateOf(torpedoId);
		state.Fore = Coord.Forward;
		state.Dorsal = Coord.Up;
		state.Starboard = Coord.Cross(Coord.Up, Coord.Forward);
	}

	private static Battle.BattleOrchestrator BattleWithTorpedo(out string torpedoId)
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
