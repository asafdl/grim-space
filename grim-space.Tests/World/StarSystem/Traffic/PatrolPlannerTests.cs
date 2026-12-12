using GrimSpace.Math.Grid;
using GrimSpace.Math.Routes;
using GrimSpace.Run.Persistence;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Agents;
using GrimSpace.World.StarSystem.FleetSpawner;
using GrimSpace.World.StarSystem.Generation;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Units;
using MapFleetState = GrimSpace.World.StarSystem.Units.State;

namespace GrimSpace.Tests.World.StarSystem.Traffic;

[StarSystemTestSuite]
public sealed class PatrolPlannerTests(StarMapFixture maps)
{
	[Fact]
	public void RoutePatrol_UsesConnectedLanesAndTriesReverseLast()
	{
		var map = maps.Template(42);
		var plan = SupplySystemPlan.Copper;
		var refinery = map.DocksByPoiId[plan.RefineryPoiId].Id;
		var mine = map.DocksByPoiId[plan.ExtractionPoiId].Id;
		var storage = map.DocksByPoiId[plan.StoragePoiId].Id;
		var tradeHub = map.DocksByPoiId[plan.TradeHubPoiId].Id;

		var destinations = PatrolPlanner.RoutePatrolDestinations(map, "patrol-1", refinery, mine, 4).ToArray();

		Assert.Equal(mine, destinations[^1]);
		Assert.Equal(new[] { storage, tradeHub }.Order(StringComparer.Ordinal),
			destinations[..^1].Order(StringComparer.Ordinal));
	}

	[Fact]
	public void RoutePatrol_ChoicesAreRepeatableButNotFixedToOneLane()
	{
		var map = maps.Template(42);
		var plan = SupplySystemPlan.Copper;
		var refinery = map.DocksByPoiId[plan.RefineryPoiId].Id;
		var mine = map.DocksByPoiId[plan.ExtractionPoiId].Id;

		string[] Choices(string fleetId) => Enumerable.Range(0, 16)
			.Select(leg => PatrolPlanner.RoutePatrolDestinations(map, fleetId, refinery, mine, leg).First())
			.ToArray();

		var firstPatrol = Choices("patrol-1");
		Assert.Equal(firstPatrol, Choices("patrol-1"));
		Assert.Equal(2, firstPatrol.Distinct(StringComparer.Ordinal).Count());
		Assert.False(firstPatrol.SequenceEqual(Choices("patrol-2")));
	}

	[Fact]
	public void RoutePatrol_ThreeOptimalityFleetsTravelAndMakeIndependentDockStops()
	{
		using var orchestrator = StarSystemOrchestrator.FromMap(maps.Fresh(42));
		var map = orchestrator.Map;
		var patrols = map.FleetRegistry.All.Select(fleet => fleet.State)
			.Where(state => state.RoutePatrol is not null).ToArray();
		Assert.Equal(3, patrols.Length);
		Assert.Equal(3, patrols.Select(patrol => map.DockAt(patrol)!.Id).Distinct().Count());
		Assert.All(patrols, patrol =>
		{
			Assert.Equal(EFaction.TheOptimality, patrol.Faction);
			Assert.Empty(patrol.ChoreDockIds);
		});

		orchestrator.AdvanceTick();
		foreach (var patrol in patrols)
			AssertConnectedJourney(map, patrol);

		var stops = new Dictionary<string, int>(StringComparer.Ordinal);
		for (var i = 0; i < 900 && stops.Count < patrols.Length; i++)
		{
			orchestrator.AdvanceTick();
			foreach (var patrol in patrols)
			{
				if (map.DockAt(patrol) is null || !stops.TryAdd(patrol.Id, patrol.RoutePatrol!.CompletedLegs))
					continue;

				Assert.False(WorkScheduler.HasAssignment(map, patrol.Id));
				Assert.Equal(orchestrator.Tick + 5, orchestrator.RuntimeFor(patrol.Id).ActionCooldownUntilTick);
			}
		}

		Assert.Equal(new[] { 3, 4, 5 }, stops.Values.Order());
	}

	[Fact]
	public void RoutePatrol_ResumesFromSavedDockStop()
	{
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(maps.Fresh(42));
		var map = orchestrator.Map;
		var patrol = map.FleetRegistry.All.Select(fleet => fleet.State)
			.Single(state => state.RoutePatrol?.LegsUntilDock == 3);
		for (var i = 0; i < 900 && patrol.RoutePatrol!.CompletedLegs < 3; i++)
			orchestrator.AdvanceTick();

		Assert.Equal(3, patrol.RoutePatrol!.CompletedLegs);
		Assert.IsType<FleetTravel.AtRest>(patrol.Travel);
		var registry = PersistenceRegistry.CreateDefault();
		var restoredMap = SaveDtoMapper.RestoreStarMap(SaveDtoMapper.CaptureStarMap(map, registry), registry);
		using var restored = StarSystemTestHarness.CreateOrchestrator(restoredMap);
		SaveDtoMapper.RestoreRuntime(
			SaveDtoMapper.CaptureRuntime(patrol.Id, orchestrator.RuntimeFor(patrol.Id), registry),
			restored.RuntimeFor(patrol.Id), registry);
		var restoredPatrol = restoredMap.StateOf(patrol.Id);

		Assert.Equal(patrol.RoutePatrol, restoredPatrol.RoutePatrol);
		restored.AdvanceTicks(4);
		Assert.Equal(patrol.Travel, restoredPatrol.Travel);
		restored.AdvanceTick();
		AssertConnectedJourney(restoredMap, restoredPatrol);
	}

	[Fact]
	public void RoamingPirate_AvoidsAPatrolOnItsNormalRoute()
	{
		var baselineMap = maps.Fresh(42);
		var origin = new Coord(450, 0, 450);
		var baseline = AddRoamingPirate(baselineMap, origin, patrolRadius: 100);
		using var original = StarSystemTestHarness.CreateOrchestrator(baselineMap);
		original.AdvanceTick();
		var path = original.RuntimeFor(baseline.Id).CachedPath!;
		var patrolPosition = Enumerable.Range(17, path.DurationTicks(baseline.SpeedPerTick) - 16)
			.Select(tick => path.SampleAtElapsed(tick, baseline.SpeedPerTick).Position)
			.First(position => RouteGeometry.Distance(origin, position) is > 80 and <= 120);

		var map = maps.Fresh(42);
		var pirate = AddRoamingPirate(map, origin, patrolRadius: 100);
		PlacePatrol(map, patrolPosition);
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(map);
		orchestrator.AdvanceTick();

		Assert.IsType<FleetTravel.Journey>(pirate.Travel);
		Assert.All(orchestrator.RuntimeFor(pirate.Id).CachedPath!.Legs, leg =>
			Assert.True(RouteGeometry.PointToPolylineDistance(patrolPosition, leg.Points) >= 32));
	}

	[Theory]
	[InlineData(false, false, 85, true)]
	[InlineData(false, false, 86, false)]
	[InlineData(true, false, 15, false)]
	[InlineData(false, true, 15, false)]
	public void RoamingPirate_OnlyInterruptsItsJourneyForAnUndockedPatrol(
		bool contractPirate, bool patrolDocked, int initialDistance, bool shouldFlee)
	{
		var map = maps.Fresh(42);
		var dock = map.DocksByPoiId[SupplySystemPlan.Copper.AdministrativePoiId];
		var patrolPosition = patrolDocked ? dock.Position : new Coord(450, 0, 450);
		var origin = patrolPosition + new Coord(-initialDistance, 0, 0);
		var destination = patrolPosition + new Coord(40, 0, 0);
		var pirate = AddRoamingPirate(map, origin, contractPirate ? "scripted" : null);
		PlacePatrol(map, patrolPosition, patrolDocked);
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(map);
		if (patrolDocked)
		{
			var patrol = map.FleetRegistry.All.Select(fleet => fleet.State)
				.Single(state => state.RoutePatrol is not null && map.DockAt(state)?.Id == dock.Id);
			orchestrator.RuntimeFor(patrol.Id).ActionCooldownUntilTick = orchestrator.Tick + 5;
		}

		orchestrator.CommitSetup(new MoveAction(
			pirate.Id, pirate.Id, destination, TransitPath.FromPoints([origin, destination], [1, 1])));
		var initialJourney = Assert.IsType<FleetTravel.Journey>(pirate.Travel);
		orchestrator.AdvanceTick();

		var journey = Assert.IsType<FleetTravel.Journey>(pirate.Travel);
		if (!shouldFlee)
		{
			Assert.Equal(initialJourney, journey);
			return;
		}

		Assert.NotEqual(initialJourney.Id, journey.Id);
		Assert.True(RouteGeometry.Distance(journey.Destination, patrolPosition)
			> RouteGeometry.Distance(journey.Origin, patrolPosition));
		Assert.Equal(orchestrator.Tick + 8, orchestrator.RuntimeFor(pirate.Id).ActionCooldownUntilTick);
		orchestrator.AdvanceTick();
		Assert.Equal(journey, pirate.Travel);
	}

	private static MapFleetState AddRoamingPirate(
		StarMap map, Coord position, string? contractId = null, int patrolRadius = 60)
	{
		const string id = "pirate-roaming-test";
		var fleet = Factory.Create(new Spawn(
			id, EType.PirateFleet, position, 5, 6, 120, [],
			EFaction.Pirates, PatrolRadius: patrolRadius, SourceContractId: contractId));
		fleet.State.SpawnerSource = EFleetSpawnerSource.RandomArea;
		map.FleetRegistry.Add(fleet);
		return fleet.State;
	}

	private static void PlacePatrol(StarMap map, Coord position, bool leaveDocked = false)
	{
		var patrols = map.FleetRegistry.All.Where(fleet => fleet.State.RoutePatrol is not null).ToArray();
		var selected = leaveDocked
			? patrols.Single(patrol => map.DockAt(patrol.State)?.Position == position)
			: patrols[0];
		foreach (var patrol in patrols.Where(patrol => patrol != selected))
			map.FleetRegistry.Remove(patrol.State.Id);
		selected.State.Travel = new FleetTravel.AtRest(position);
	}

	private static void AssertConnectedJourney(StarMap map, MapFleetState patrol)
	{
		var journey = Assert.IsType<FleetTravel.Journey>(patrol.Travel);
		var fromDock = map.DocksByPosition[journey.Origin].Id;
		var toDock = map.DocksByPosition[journey.Destination].Id;
		Assert.Contains(map.RoutesById.Values, route =>
			(route.DockAId == fromDock && route.DockBId == toDock)
			|| (route.DockBId == fromDock && route.DockAId == toDock));
	}
}
