using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Core.Dfs;
using GrimSpace.Math.Grid;
using GrimSpace.Tests.Dfs;
using GrimSpace.Units.Loadouts.Abilities;
using BattleDef = GrimSpace.Core.Actions.IActionDef<GrimSpace.Core.Actions.IAction, GrimSpace.Battle.World.BattleWorld, GrimSpace.Battle.Runtime.ActorRuntime, GrimSpace.Core.Actions.IEffect<GrimSpace.Battle.World.BattleWorld, GrimSpace.Battle.Runtime.ActorRuntime>>;

namespace GrimSpace.Tests.Ai;

[BattleTestSuite]
public sealed class BattleSearchVisitTests
{
	[Fact]
	public void EquivalentSearchLocalBombsHaveTheSameVisitKeyWithoutRewritingActions()
	{
		var anchor = CreateSource();
		var visit = BattleSearchVisit.ForCapabilitySearch(anchor);
		var first = Launch(anchor, "first");
		var second = Launch(anchor, "second");

		Assert.Equal(visit(first, "player").State, visit(second, "player").State);
		Assert.Equal(visit(first, "player").Budget, visit(second, "player").Budget);
		Assert.Equal(BattleSearchVisit.ForCapabilities(first, "player").State,
			BattleSearchVisit.ForCapabilities(second, "player").State);
		Assert.Equal("first", Assert.IsType<VoidBombAction>(Assert.Single(first.Actions)).SpawnedUnitId);
		Assert.Equal("second", Assert.IsType<VoidBombAction>(Assert.Single(second.Actions)).SpawnedUnitId);
	}

	[Fact]
	public void ForCapabilitiesDamageFingerprintIgnoresBombEngineIds()
	{
		var first = Launch(CreateSource(), "bomb-a");
		var second = Launch(CreateSource(), "bomb-b");

		Assert.Equal(
			BattleSearchVisit.ForCapabilities(first, "player").State,
			BattleSearchVisit.ForCapabilities(second, "player").State);
	}

	[Theory]
	[InlineData("position")]
	[InlineData("facing")]
	[InlineData("projectile")]
	[InlineData("fuel")]
	[InlineData("hull")]
	[InlineData("status")]
	[InlineData("temporary-shield")]
	[InlineData("cooldown")]
	[InlineData("heat-vents")]
	[InlineData("pending-heat-refund")]
	[InlineData("cover")]
	public void DifferentGameplayStatesAreNotMerged(string difference)
	{
		var anchor = CreateSource();
		var visit = BattleSearchVisit.ForCapabilitySearch(anchor);
		var first = Launch(anchor, "first");
		var second = Launch(anchor, "second");
		var bomb = second.World.StateOf("second");
		var actor = second.World.StateOf("player");
		switch (difference)
		{
			case "position":
				bomb.Position += Coord.Forward;
				break;
			case "facing":
				bomb.Fore = Coord.Forward;
				bomb.Dorsal = Coord.Up;
				bomb.Starboard = Coord.Cross(bomb.Dorsal, bomb.Fore);
				break;
			case "projectile":
				bomb.Projectile = bomb.RequireProjectile() with { BlastRadius = 9 };
				break;
			case "fuel":
				bomb.FuelRemaining++;
				break;
			case "hull":
				bomb.CurrentHullPoints++;
				break;
			case "status":
				bomb.Statuses.Add(new SpawnedAllyDamageBuff());
				break;
			case "temporary-shield":
				TemporaryShields.GrantPerFace(actor, "extra", 10);
				break;
			case "cooldown":
				actor.OverchargeEnginesCooldownRemaining = 1;
				break;
			case "heat-vents":
				actor.HeatVentsUsedThisTurn = true;
				break;
			case "pending-heat-refund":
				actor.MountRuntimeFor(actor.FindInstalled(EAbilityKind.VoidBombLauncher)!.Mount)
					.PendingHeatRefund = 60;
				break;
			case "cover":
				second.World.AddNonUnit(AsteroidBelt.Create("cover", actor.Position, second.World.Grid, 40));
				break;
		}

		Assert.NotEqual(visit(first, "player").State, visit(second, "player").State);
	}

	[Fact]
	public void CapabilityVisitKeepsPendingRefundDistinctAtEqualHeat()
	{
		var anchor = CreateSource();
		var first = anchor.Fork();
		var second = anchor.Fork();
		var firstActor = first.World.StateOf("player");
		var secondActor = second.World.StateOf("player");
		firstActor.Heat = 40;
		secondActor.Heat = 40;
		var mount = firstActor.FindInstalled(EAbilityKind.VoidBombLauncher)!.Mount;
		secondActor.MountRuntimeFor(mount).PendingHeatRefund = 60;

		Assert.NotEqual(
			BattleSearchVisit.ForCapabilities(first, "player").State,
			BattleSearchVisit.ForCapabilities(second, "player").State);
	}

	[Fact]
	public void EquivalentOverdriveClosuresAndTemporaryGrantIdsDoNotSplitTheState()
	{
		var anchor = CreateSource();
		var visit = BattleSearchVisit.ForCapabilitySearch(anchor);
		var first = Launch(anchor, "first");
		var second = Launch(anchor, "second");
		HeatChangeEffect.FillToCapacity().Apply(first.World, first.RuntimeFor("player"), "player");
		HeatChangeEffect.FillToCapacity().Apply(second.World, second.RuntimeFor("player"), "player");
		TemporaryShields.GrantPerFace(first.World.StateOf("player"), "first-grant", 10);
		TemporaryShields.GrantPerFace(second.World.StateOf("player"), "second-grant", 10);

		Assert.Equal(visit(first, "player").State, visit(second, "player").State);
		var firstStatuses = first.World.StateOf("player").Statuses;
		var secondStatuses = second.World.StateOf("player").Statuses;
		firstStatuses.AddRange(firstStatuses.ToArray().Select(s => s.DeepCopy()));
		secondStatuses.AddRange(secondStatuses.ToArray().Select(s => s.DeepCopy()));
		Assert.Equal(visit(first, "player").State, visit(second, "player").State);
	}

	[Fact]
	public void DistinctTypedStatusesRemainDistinct()
	{
		var anchor = CreateSource();
		var visit = BattleSearchVisit.ForCapabilitySearch(anchor);
		var first = Launch(anchor, "first");
		var second = Launch(anchor, "second");
		first.World.StateOf("player").Statuses.Add(new ReinforcedHull());
		second.World.StateOf("player").Statuses.Add(new YouLittleRat());

		Assert.NotEqual(visit(first, "player").State, visit(second, "player").State);
	}

	[Fact]
	public void EquivalentBombsShareVisitKeyEvenWhenAlreadyOnTheAnchor()
	{
		// Bombs are keyed like a shot: combat parameters only. Engine ids stay for bookkeeping
		// but must not split otherwise-identical boards — including bombs that already exist
		// when the search visit is created (no "search-local spawn alias" special case).
		var first = Launch(CreateSource(), "first");
		var second = Launch(CreateSource(), "second");

		Assert.Equal(
			BattleSearchVisit.ForCapabilitySearch(first)(first, "player").State,
			BattleSearchVisit.ForCapabilitySearch(second)(second, "player").State);
		Assert.Equal("first", first.World.StateOf("first").Id);
		Assert.Equal("second", second.World.StateOf("second").Id);
	}

	[Fact]
	public void CanonicalSearchPreservesTheBestExhaustiveScoreAndReducesFrames()
	{
		var anchor = CreateSource();
		BattleDef[] definitions = [MoveDef.Instance, VoidBombDef.Instance];
		var exhaustive = ActionSearchExhaustive.Run(anchor, "player", definitions, maxDepth: 5).ToArray();
		var search = SearchBridge.Run(anchor, "player", definitions,
			new(BattleSearchVisit.ForCapabilitySearch(anchor)));
		var expected = exhaustive.Max(frame => EnemySearchInput.ScoreHeuristic(frame, anchor, "player", 0));
		var actual = Enumerable.Range(0, search.Count)
			.Max(index => EnemySearchInput.ScoreHeuristic(search.FrameAt(index), anchor, "player", 0));

		Assert.Equal(expected, actual);
		Assert.True(search.Count < exhaustive.Length);
	}

	private static BattleSimulation CreateSource()
	{
		using var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(new Coord(5, 5, 5)),
			BattleTestFixture.Enemy(new Coord(5, 2, 5)));
		var player = battle.Engine.World.StateOf("player");
		player.CurrentActionPoints = 3;
		StateMountTestKit.GrantHeat(player, 60);
		return (BattleSimulation)battle.Engine.CreateSimulation();
	}

	private static BattleSimulation Launch(BattleSimulation anchor, string spawnedId)
	{
		var simulation = anchor.Fork();
		Assert.True(simulation.TryEnqueue(new VoidBombAction("player", ESpatialOrientation.Ventral, spawnedId)));
		return simulation;
	}
}
