using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.World;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Tests.Actions;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Objectives;

[BattleTestSuite]
public sealed class ObjectiveTests
{
	private const string PlayerId = "player";

	[Fact]
	public void TorpedoDeathDoesNotEndBattleWhilePlayerAliveAndEnemyAlive()
	{
		var battle = BattleWithTorpedo(out var torpedoId);
		battle.Engine.World.StateOf(torpedoId).CurrentHullPoints = 0;
		BattleTestFixture.ResetPlayerPlanning(battle);

		_ = BattleTestActions.CommitAndResolve(battle);

		Assert.Equal(EBattleResult.Ongoing, battle.Engine.World.battleResult);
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

}
