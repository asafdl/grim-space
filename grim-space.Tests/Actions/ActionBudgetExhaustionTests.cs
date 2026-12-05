using GrimSpace.Battle.Actions;
using GrimSpace.Units.Maneuvering;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class ActionBudgetExhaustionTests
{
	private const string PlayerId = "player";

	[Fact]
	public void AfterFourCombinedStepsNoMovementRemainsLegal()
	{
		var session = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5)).PlayerAgent.Sim;
		for (var i = 0; i < 4; i++)
			Assert.True(session.TryEnqueue(new MoveStepAction(PlayerId)));

		Assert.Equal(0, session.StateOf<ActorState>(PlayerId).CurrentActionPoints);
		LegalActionProbe.AssertExhausted(session, PlayerId, MoveDef.Instance);
	}

	[Fact]
	public void OrientationUsesMpWithoutAddingToStepApCost()
	{
		var session = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5)).PlayerAgent.Sim;

		Assert.True(session.TryEnqueue(
			new HeadingTurnAction(PlayerId, EHeadingTurn.YawRight),
			new RollAction(PlayerId, ERollDirection.CounterClockwise),
			new MoveStepAction(PlayerId)));

		Assert.Equal(3, session.StateOf<ActorState>(PlayerId).CurrentActionPoints);
		Assert.Equal(1, session.StateOf<ActorState>(PlayerId).CurrentManeuverPoints);
	}

	[Fact]
	public void WeaponBudgetsRemainIndependentFromMovementAp()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 1));
		var session = battle.PlayerAgent.Sim;
		for (var i = 0; i < 4; i++)
			Assert.True(session.TryEnqueue(new MoveStepAction(PlayerId)));

		StateMountTestKit.FundAbility(session.StateOf<ActorState>(PlayerId), EAbilityKind.VoidBombLauncher);
		Assert.True(LegalActionProbe.HasAnyLegal(session, PlayerId, VoidBombDef.Instance));
		Assert.True(LegalActionProbe.HasAnyLegal(session, PlayerId, LightningCannonDef.Instance));
	}
}
