using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Movement;
using GrimSpace.Battle.Abilities;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Movement;

[BattleTestSuite]
public sealed class MovePreviewSearchTests
{
	private const string PlayerId = "player";

	[Fact]
	public void DiscoverExtensionsRetainsOneRoutePerEndPose()
	{
		var paths = Discover(new Coord(5, 5, 5));

		Assert.Equal(
			paths.Select(Key).Distinct().Count(),
			paths.Count);
		Assert.Contains(paths.GroupBy(path => path.EndPosition), group => group.Count() > 1);
	}

	[Fact]
	public void DefaultOrderingIsDeterministic()
	{
		var origin = new Coord(5, 5, 5);

		Assert.Equal(
			Discover(origin).Select(path => string.Join('|', path.Steps)),
			Discover(origin).Select(path => string.Join('|', path.Steps)));
	}

	[Fact]
	public void CurrentPositionRequiresANonemptyReturnRoute()
	{
		var origin = new Coord(5, 5, 5);
		var paths = Discover(origin);

		Assert.All(paths.Where(path => path.EndPosition == origin), path => Assert.NotEmpty(path.Steps));
		Assert.Contains(paths, path => path.EndPosition == origin);
	}

	[Fact]
	public void PriorityPhaseContainsOnlyDirectMovementRoutes()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		using var index = MovePathIndex.Start(battle.PlayerAgent.Sim, PlayerId);

		index.CompletePriority();
		var priorityPaths = index.GetExtensions([]);

		Assert.True(index.IsPriorityComplete);
		Assert.False(index.IsComplete);
		Assert.NotEmpty(priorityPaths);
		Assert.All(priorityPaths, path =>
			Assert.All(path.Steps, action => Assert.IsType<GrimSpace.Battle.Actions.MoveStepAction>(action)));
	}

	[Fact]
	public void RemainingPhaseResumesAndRetainsPriorityRoutes()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		using var index = MovePathIndex.Start(battle.PlayerAgent.Sim, PlayerId);
		index.CompletePriority();
		var priorityPoses = index.GetExtensions([]).Select(Key).ToHashSet();

		index.Complete();
		var allPaths = index.GetExtensions([]);

		Assert.True(index.IsComplete);
		Assert.Subset(allPaths.Select(Key).ToHashSet(), priorityPoses);
		Assert.Contains(allPaths, path =>
			path.Steps.Any(action => action is GrimSpace.Battle.Actions.HeadingTurnAction
				or GrimSpace.Battle.Actions.RollAction));
	}

	[Fact]
	public void RemainingPhaseAdvancesOneResultAtATime()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		using var index = MovePathIndex.Start(battle.PlayerAgent.Sim, PlayerId);
		index.CompletePriority();
		var priorityCount = index.GetExtensions([]).Count;

		Assert.True(index.AdvanceRemaining());
		Assert.False(index.IsComplete);
		Assert.Equal(priorityCount + 1, index.GetExtensions([]).Count);
	}

	[Fact]
	public void DisposingPartialIndexStopsFurtherSearch()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		using var index = MovePathIndex.Start(battle.PlayerAgent.Sim, PlayerId);
		index.CompletePriority();
		index.Dispose();

		Assert.Throws<ObjectDisposedException>(() => index.AdvanceRemaining());
		Assert.Empty(battle.PlayerAgent.Sim.Actions);
	}

	[Fact]
	public void CacheRestoresPreviousPathsAfterUndo()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(origin);
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var initial = cache.GetPaths(sim, PlayerId);
		var move = initial.First(path => path.Session.ExtensionApCost == 2);

		Assert.Equal(1, cache.BuildCount);
		Assert.True(sim.TryEnqueue(move.Session.Steps.Cast<IAction>().ToArray()));

		var extensions = cache.GetPaths(sim, PlayerId);
		Assert.Equal(2, cache.BuildCount);
		Assert.NotEmpty(extensions);

		sim.Dequeue(0);
		var afterUndo = cache.GetPaths(sim, PlayerId);

		Assert.Equal(2, cache.BuildCount);
		Assert.Same(initial, afterUndo);
		Assert.Equal(initial.Select(route => PathKey(route.Session)), afterUndo.Select(route => PathKey(route.Session)));
	}

	[Fact]
	public void CachedBranchMatchesFreshSearch()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(origin);
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var move = cache.GetPaths(sim, PlayerId)
			.First(path => path.Session.ExtensionApCost == 1);
		Assert.True(sim.TryEnqueue(move.Session.Steps.Cast<IAction>().ToArray()));

		var cached = cache.GetPaths(sim, PlayerId);
		var fresh = MovePathEndpoints.DiscoverExtensions(sim, PlayerId);

		Assert.Equal(fresh.Select(PathKey), cached.Select(route => PathKey(route.Session)));
	}

	[Fact]
	public void CacheReusesPathsWhenNonMovementQueueChanges()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(origin),
			BattleTestFixture.Enemy(origin + new Coord(20, 0, 0)),
			BattleTestFixture.Grid(40));
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var firstMove = cache.GetPaths(sim, PlayerId)
			.First(path => path.Session.ExtensionApCost == 1);
		Assert.True(sim.TryEnqueue(firstMove.Session.Steps.Cast<IAction>().ToArray()));
		var afterMove = cache.GetPaths(sim, PlayerId);

		Assert.True(sim.TryEnqueue(new LightningCannonAction(PlayerId)));
		var afterWeapon = cache.GetPaths(sim, PlayerId);

		Assert.Same(afterMove, afterWeapon);
		Assert.Equal(
			afterMove.Select(route => PathKey(route.Session)),
			afterWeapon.Select(route => PathKey(route.Session)));
		Assert.Equal(2, cache.BuildCount);
	}

	[Fact]
	public void CacheInvalidatesWhenQueuedSpawnBlocksCells()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(origin);
		StateMountTestKit.FundAbility(battle.Engine.World.StateOf(PlayerId), EAbilityKind.VoidBombLauncher);
		BattleTestFixture.ResetPlayerPlanning(battle);
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var initial = cache.GetPaths(sim, PlayerId);
		var (launchCell, _, _) = VoidBombMount.LaunchPose(
			sim.World.StateOf(PlayerId),
			ESpatialOrientation.Ventral);
		Assert.Contains(
			initial,
			route => route.Session.EndPosition == launchCell);

		Assert.True(sim.TryEnqueue(VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral)));
		var afterSpawn = cache.GetPaths(sim, PlayerId);
		var fresh = MovePathEndpoints.DiscoverExtensions(sim, PlayerId);

		Assert.Equal(2, cache.BuildCount);
		Assert.NotSame(initial, afterSpawn);
		Assert.Equal(fresh.Select(PathKey), afterSpawn.Select(route => PathKey(route.Session)));
		Assert.DoesNotContain(
			afterSpawn,
			route => route.Session.EndPosition == launchCell);
	}

	[Fact]
	public void CacheReusesPathsWhenOnlyWeaponQueued()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(origin),
			BattleTestFixture.Enemy(origin + new Coord(20, 0, 0)),
			BattleTestFixture.Grid(40));
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var initial = cache.GetPaths(sim, PlayerId);

		Assert.True(sim.TryEnqueue(new LightningCannonAction(PlayerId)));
		var afterWeapon = cache.GetPaths(sim, PlayerId);

		Assert.Same(initial, afterWeapon);
		Assert.Equal(1, cache.BuildCount);
	}

	[Fact]
	public void CacheInvalidatesWhenOverchargeEnginesRefreshesAp()
	{
		var origin = new Coord(5, 5, 5);
		var player = BattleTestFixture.Player(origin, actionPoints: 1);
		var enemy = BattleTestFixture.Enemy(origin + new Coord(20, 0, 0));
		var pilots = new Dictionary<string, PilotBattleSnapshot?>(StringComparer.Ordinal)
		{
			[PlayerId] = PilotBattleSnapshot.FromSkills("pilot", [EPilotSkillId.OverchargeEngines]),
		};
		var battle = BattleTestFixture.BeginSimulation(
			player,
			enemy,
			BattleTestFixture.Grid(40),
			pilotsByActorId: pilots);
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var before = cache.GetPaths(sim, PlayerId);
		var beforeReach = before.Max(route => route.Session.ExtensionApCost);

		Assert.True(sim.TryEnqueue(OverchargeEnginesDef.Instance.Bind(PlayerId)));
		var after = cache.GetPaths(sim, PlayerId);
		var fresh = MovePathEndpoints.DiscoverExtensions(sim, PlayerId);

		Assert.Equal(2, cache.BuildCount);
		Assert.NotSame(before, after);
		Assert.Equal(fresh.Select(PathKey), after.Select(route => PathKey(route.Session)));
		Assert.True(after.Max(route => route.Session.ExtensionApCost) > beforeReach);
	}

	[Fact]
	public void EveryCachedBranchExtensionReplaysFromItsMovementPrefix()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(origin);
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var branch = cache.GetPaths(sim, PlayerId)
			.First(path => path.Session.ExtensionApCost == 2);
		Assert.True(sim.TryEnqueue(branch.Session.Steps.Cast<IAction>().ToArray()));

		foreach (var extension in cache.GetPaths(sim, PlayerId))
		{
			var trial = sim.Fork();
			Assert.True(
				trial.TryEnqueue(extension.Session.Steps.Cast<IAction>().ToArray()),
				$"Cached extension to {extension.Session.EndPosition} was not replayable.");
		}
	}

	[Fact]
	public void HitOpportunitiesLazyComputeOncePerRoute()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(origin),
			BattleTestFixture.Enemy(origin + Coord.Forward * 6),
			BattleTestFixture.Grid(20));
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var route = cache.GetPaths(sim, PlayerId)
			.First(path => path.Session.EndPosition == origin);

		Assert.Equal(0, route.ComputeCount);
		var first = route.GetHitOpportunities(sim, PlayerId);
		Assert.Equal(1, route.ComputeCount);
		var second = route.GetHitOpportunities(sim, PlayerId);

		Assert.Equal(1, route.ComputeCount);
		Assert.Same(first, second);
	}

	[Fact]
	public void HitOpportunitiesReusePriorRouteWithoutRecompute()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(origin),
			BattleTestFixture.Enemy(origin + Coord.Forward * 6),
			BattleTestFixture.Grid(20));
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var routes = cache.GetPaths(sim, PlayerId);
		var routeA = routes[0];
		var routeB = routes[1];

		routeA.GetHitOpportunities(sim, PlayerId);
		routeB.GetHitOpportunities(sim, PlayerId);
		Assert.Equal(1, routeA.ComputeCount);
		Assert.Equal(1, routeB.ComputeCount);

		routeA.GetHitOpportunities(sim, PlayerId);

		Assert.Equal(1, routeA.ComputeCount);
	}

	[Fact]
	public void EmptyHitOpportunitiesAreMemoized()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(origin),
			BattleTestFixture.Enemy(new Coord(0, 0, 0)),
			BattleTestFixture.Grid(20));
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var route = cache.GetPaths(sim, PlayerId)
			.First(path => path.Session.EndPosition == origin);

		var first = route.GetHitOpportunities(sim, PlayerId);
		var second = route.GetHitOpportunities(sim, PlayerId);

		Assert.Empty(first);
		Assert.Same(first, second);
		Assert.Equal(1, route.ComputeCount);
	}

	[Fact]
	public void RepeatedRequestForSameStateUsesCachedPaths()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginSimulation(origin);
		var sim = battle.PlayerAgent.Sim;
		var cache = new MovePreviewCache();
		var first = cache.GetPaths(sim, PlayerId);

		var second = cache.GetPaths(sim, PlayerId);

		Assert.Same(first, second);
		Assert.Equal(1, cache.BuildCount);
	}

	private static string Key(MovePathSession path) =>
		$"{path.EndPosition}|{path.EndBasis.Forward}|{path.EndBasis.Up}";

	private static string PathKey(MovePathSession path) =>
		$"{Key(path)}|{string.Join(',', path.Steps)}";

	private static IReadOnlyList<MovePathSession> Discover(Coord origin)
	{
		var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(origin),
			BattleTestFixture.Enemy(new Coord(0, 0, 0)),
			BattleTestFixture.Grid(20));
		return MovePathEndpoints.DiscoverExtensions(battle.PlayerAgent.Sim, PlayerId);
	}
}
