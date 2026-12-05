using GrimSpace.Battle;
using GrimSpace.Battle.ActivationRound;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[IntegrationTestSuite]
public sealed class CarrierRepurposedMinerIntegrationTests
{
	[Fact]
	public void ResolveTurn_CarrierDeploysAndActivatesRepurposedMinerSameCycle()
	{
		var battle = BattleTestFixture.BeginCarrierVsPlayer(new Coord(0, 5, 5), new Coord(8, 5, 5));
		var carrierId = BattleTestFixture.FirstEnemyId(battle);
		var carrier = battle.Engine.World.StateOf(carrierId);
		carrier.CurrentActionPoints = 0;
		carrier.CurrentManeuverPoints = 0;
		StateMountTestKit.GrantHeat(carrier, CatalogExpectations.DefaultMinerBaySpec().HeatCost);

		var replay = BattleTestActions.CommitAndResolve(battle);

		var repurposedMiner = Assert.Single(
			UnitRegistry.For(battle.Engine.World).All,
			unit => unit.State.Type == EType.RepurposedMiner);
		Assert.Equal(carrierId, repurposedMiner.State.ParentId);

		Assert.Contains(replay.History, entry => entry is SpawnRepurposedMinerAction { ActorId: var actorId } && actorId == carrierId);
		Assert.Contains(
			replay.History,
			entry => entry is Record<SpawnFacts> { Value: var spawn }
				&& spawn.SourceId == carrierId
				&& spawn.TargetId == repurposedMiner.State.Id
				&& spawn.EntityType == EType.RepurposedMiner);
		Assert.Contains(
			replay.History,
			entry => entry is Record<UnitActivationRoundPhase> { Value: var phase }
				&& phase.UnitId == repurposedMiner.State.Id
				&& phase.Phase == EUnitActivationPhase.End);
	}

	[Fact]
	public void ResolveTurn_SpawnedRepurposedMinerCanFireScrapDroneSwarmSameCycle()
	{
		var grid = BattleTestFixture.Grid();
		var carrierPos = new Coord(5, 5, 5);
		var player = BattleTestFixture.Player(new Coord(0, 5, 5));
		var carrier = BattleTestFixture.Carrier(carrierPos);
		carrier.State.Fore = new Coord(1, 0, 0);
		carrier.State.Dorsal = Coord.Up;
		carrier.State.Starboard = Coord.Cross(carrier.State.Dorsal, carrier.State.Fore);
		carrier.State.CurrentActionPoints = 0;

		var (_, fore, dorsal) = MinerBayMount.LaunchPose(carrier.State, ESpatialOrientation.Ventral);
		var repurposedMinerFrame = new BodyFrame(
			carrierPos + BodyFrame.From(carrier.State).Step(ESpatialOrientation.Ventral),
			fore,
			dorsal,
			Coord.Cross(dorsal, fore));
		player.State.Position = repurposedMinerFrame.ToWorld(0, 1, 0);

		var battle = BattleTestFixture.BeginSimulation(player, carrier, grid);
		StateMountTestKit.GrantHeat(
			battle.Engine.World.StateOf(carrier.State.Id),
			CatalogExpectations.DefaultMinerBaySpec().HeatCost);
		var replay = BattleTestActions.CommitAndResolve(battle);

		var repurposedMiner = Assert.Single(
			UnitRegistry.For(battle.Engine.World).All,
			unit => unit.State.Type == EType.RepurposedMiner);
		Assert.Contains(
			replay.Actions,
			action => action is ScrapDroneSwarmAction { ActorId: var actorId } && actorId == repurposedMiner.State.Id);
	}
}
