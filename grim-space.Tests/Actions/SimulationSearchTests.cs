using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Battle.Abilities;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Dfs;
using GrimSpace.Core.Engine;
using GrimSpace.Core.Log;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class SimulationSearchTests
{
	private const string PlayerId = "player";

	[Fact]
	public void LightningCannonBudgetEnforcedBySimulationTryEnqueue()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var session = battle.PlayerAgent.Sim;
		var lightningCannon = new LightningCannonAction(PlayerId);

		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.Fighter, EAbilityKind.LightningCannon), StateMountTestKit.UsesRemaining(session.StateOf<ActorState>(PlayerId), EAbilityKind.LightningCannon));
		Assert.True(session.TryEnqueue(lightningCannon));
		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.Fighter, EAbilityKind.LightningCannon) - 1, StateMountTestKit.UsesRemaining(session.StateOf<ActorState>(PlayerId), EAbilityKind.LightningCannon));
		Assert.False(session.TryEnqueue(new LightningCannonAction(PlayerId)));
	}

	[Fact]
	public void ScrapDroneSwarmBudgetEnforcedBySimulationTryEnqueue()
	{
		var battle = BattleTestFixture.BeginScrapSimulation(new Coord(5, 5, 5));
		var session = battle.PlayerAgent.Sim;

		Assert.True(session.TryEnqueue(new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Port)));
		Assert.False(session.TryEnqueue(new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Port)));
		Assert.True(session.TryEnqueue(new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Starboard)));
	}

	[Fact]
	public void PeekReturnsNullForIllegalAction()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var session = battle.PlayerAgent.Sim;

		Assert.True(session.TryEnqueue(new LightningCannonAction(PlayerId)));
		Assert.Null(session.Peek(new LightningCannonAction(PlayerId)));
	}

	[Fact]
	public void PeekReturnsFrameForLegalActionWithoutMutatingQueue()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var session = battle.PlayerAgent.Sim;
		var lightningCannon = new LightningCannonAction(PlayerId);

		var peek = session.Peek(lightningCannon);
		Assert.NotNull(peek);
		Assert.Empty(session.Actions);
		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.Fighter, EAbilityKind.LightningCannon), StateMountTestKit.UsesRemaining(session.StateOf<ActorState>(PlayerId), EAbilityKind.LightningCannon));
	}

	[Fact]
	public void LegalCapabilitiesIncludeTorpedoesWithoutApplyingSpawnEffects()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		StateMountTestKit.FundAbility(battle.Engine.World.StateOf(PlayerId), EAbilityKind.VoidBombLauncher);
		BattleTestFixture.ResetPlayerPlanning(battle);
		var session = battle.PlayerAgent.Sim;

		var actions = Capabilities.LegalCapabilities(session, PlayerId);

		Assert.Equal(1, actions.Count(action => action is VoidBombAction));
		Assert.Empty(session.Actions);
		Assert.Equal(0, StateMountTestKit.PendingHeatRefund(session.StateOf<ActorState>(PlayerId), EAbilityKind.VoidBombLauncher));
		Assert.DoesNotContain(
			UnitRegistry.For(session.World).All,
			unit => unit.State.Type == GrimSpace.Units.Enums.EType.VoidBomb);
	}

	[Fact]
	public void MoveOnlySearch_StaysWithinDepthLimit()
	{
		const int expectedMaxDepth = 12;
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var maxDepth = 0;

		foreach (var frame in SearchBridge.Enumerate(
			battle.PlayerAgent.Sim, PlayerId, new[] { MoveDef.Instance },
			new SearchInput<BattleWorld, ActorRuntime>(BattleSearchVisit.ForCapabilities),
			TestContext.Current.CancellationToken))
			maxDepth = System.Math.Max(maxDepth, frame.Depth);

		Assert.True(maxDepth <= expectedMaxDepth, maxDepth.ToString());
	}

	[Fact]
	public void SearchWithQueuedActionsDoesNotMutateSimulation()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(origin);
		var session = battle.PlayerAgent.Sim;
		var heading = new HeadingTurnAction(
			PlayerId,
			GrimSpace.Units.Maneuvering.EHeadingTurn.YawRight);

		Assert.True(session.TryEnqueue(heading));
		var actionsBefore = session.Actions.ToList();
		var apBefore = session.StateOf<ActorState>(PlayerId).CurrentActionPoints;

		var foundExtension = false;
		foreach (var frame in SearchBridge.Enumerate(
			session,
			PlayerId,
			Capabilities.Movement,
			new SearchInput<BattleWorld, ActorRuntime>(BattleSearchVisit.ForCapabilities),
			TestContext.Current.CancellationToken))
		{
			if (frame.Actions.Count > actionsBefore.Count)
			{
				foundExtension = true;
				break;
			}
		}

		Assert.Equal(actionsBefore, session.Actions);
		Assert.Equal(apBefore, session.StateOf<ActorState>(PlayerId).CurrentActionPoints);
		Assert.True(foundExtension);
	}
}
