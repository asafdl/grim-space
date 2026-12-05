using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Tests.Actions;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Movement;

[BattleTestSuite]
public sealed class VoidBombMovementTests
{
	private const string PlayerId = "player";

	[Fact]
	public void ForwardAndLateralStepsUseTorpedoCosts()
	{
		var body = CatalogExpectations.DefaultVoidBombLauncher();
		var (sim, torpedoId) = CreateSimulation();
		var state = sim.StateOf<ActorState>(torpedoId);

		Assert.True(sim.TryEnqueue(new VoidBombMoveStepAction(torpedoId, ESpatialOrientation.Port)));
		Assert.Equal(
			body.MovementActionPoints - body.LateralMoveApCost,
			state.CurrentActionPoints);

		Assert.True(sim.TryEnqueue(new VoidBombMoveStepAction(torpedoId, ESpatialOrientation.Forward)));
		Assert.Equal(
			body.MovementActionPoints - body.LateralMoveApCost - body.ForwardMoveApCost,
			state.CurrentActionPoints);
	}

	[Fact]
	public void LateralMovementDoesNotRotate()
	{
		var (sim, torpedoId) = CreateSimulation();
		var state = sim.StateOf<ActorState>(torpedoId);
		var basis = (state.Fore, state.Dorsal, state.Starboard);

		Assert.True(sim.TryEnqueue(new VoidBombMoveStepAction(torpedoId, ESpatialOrientation.Dorsal)));

		Assert.Equal(basis, (state.Fore, state.Dorsal, state.Starboard));
	}

	[Fact]
	public void RetroMovementIsIllegal()
	{
		var (sim, torpedoId) = CreateSimulation();

		Assert.False(sim.TryEnqueue(new VoidBombMoveStepAction(torpedoId, ESpatialOrientation.Retro)));
	}

	[Fact]
	public void FullActivationAllowsFourForwardOrTwoLateralSteps()
	{
		var (forwardSim, forwardId) = CreateSimulation();
		var (lateralSim, lateralId) = CreateSimulation();

		for (var step = 0; step < 4; step++)
			Assert.True(forwardSim.TryEnqueue(new VoidBombMoveStepAction(forwardId, ESpatialOrientation.Forward)));

		Assert.False(forwardSim.TryEnqueue(new VoidBombMoveStepAction(forwardId, ESpatialOrientation.Forward)));
		Assert.True(lateralSim.TryEnqueue(new VoidBombMoveStepAction(lateralId, ESpatialOrientation.Port)));
		Assert.True(lateralSim.TryEnqueue(new VoidBombMoveStepAction(lateralId, ESpatialOrientation.Port)));
		Assert.False(lateralSim.TryEnqueue(new VoidBombMoveStepAction(lateralId, ESpatialOrientation.Port)));
	}

	private static (BattleSimulation Sim, string TorpedoId) CreateSimulation()
	{
		var battle = TurnOrchestrationTests.CreateOrchestrator(
			new Coord(5, 5, 5),
			new Coord(0, 0, 0));
		StateMountTestKit.FundAbility(battle.Engine.World.StateOf(PlayerId), EAbilityKind.VoidBombLauncher);
		battle.Engine.Commit(VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral));
		var torpedo = Assert.Single(
			UnitRegistry.For(battle.Engine.World).All,
			unit => unit.State.Type == EType.VoidBomb);
		torpedo.State.Position = new Coord(5, 5, 5);
		torpedo.State.Fore = Coord.Forward;
		torpedo.State.Dorsal = Coord.Up;
		torpedo.State.Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		return (battle.Engine.CreateSimulation(), torpedo.State.Id);
	}
}
