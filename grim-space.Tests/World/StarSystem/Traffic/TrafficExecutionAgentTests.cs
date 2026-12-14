using GrimSpace.Core.Engine;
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
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Tests.World.StarSystem;

namespace GrimSpace.Tests.World.StarSystem.Traffic;

[StarSystemTestSuite]
public sealed class TrafficExecutionAgentTests(StarMapFixture maps)
{
	[Fact]
	public void PlanAndPublish_ReadyUnitPublishesMove()
	{
		var map = maps.Fresh(42);
		var unit = map.FleetRegistry.All.First(candidate => candidate.State.HasChoreAtDock(map));
		var (agent, sink) = CreateAgent(map, unit.State.Id);

		agent.SetCanWork(true);
		agent.PlanAndPublish();

		Assert.True(sink.TryTakeBatch(unit.State.Id, out var batch));
		Assert.IsType<MoveAction>(Assert.Single(batch.Actions));
	}

	[Fact]
	public void PlanAndPublish_UsesCurrentLiveState()
	{
		var map = maps.Fresh(42);
		var unit = map.FleetRegistry.All.First(candidate => candidate.State.HasChoreAtDock(map));
		var (agent, sink) = CreateAgent(map, unit.State.Id);

		agent.SetCanWork(true);
		agent.PlanAndPublish();
		Assert.True(sink.TryTakeBatch(unit.State.Id, out _));

		AssignWork(map, unit);

		agent.PlanAndPublish();
		Assert.False(sink.TryTakeBatch(unit.State.Id, out var batch));
	}

	[Fact]
	public void PlanAndPublish_WaitsForScheduledBeginWork()
	{
		var map = maps.Fresh(42);
		var unit = map.FleetRegistry.All.First(candidate => candidate.State.HasChoreAtDock(map));
		var dockId = map.DockAt(unit.State)!.Id;
		var poiId = map.DocksById[dockId].PoiId;
		var (agent, sink) = CreateAgent(map, unit.State.Id);

		WorkScheduler.ReserveOnArrival(map, unit.State.Id, dockId);

		agent.SetCanWork(true);
		agent.PlanAndPublish();

		Assert.False(sink.TryTakeBatch(unit.State.Id, out _));
	}

	[Fact]
	public void PlanAndPublish_WorkingUnitPublishesNothing()
	{
		var map = maps.Fresh(42);
		var unit = map.FleetRegistry.All.First(candidate => candidate.State.HasChoreAtDock(map));
		var (agent, sink) = CreateAgent(map, unit.State.Id);

		AssignWork(map, unit);

		agent.SetCanWork(true);
		agent.PlanAndPublish();

		Assert.False(sink.TryTakeBatch(unit.State.Id, out _));
	}

	[Fact]
	public void CivilianSteersAroundPirateWithoutChangingItsNextStop()
	{
		var map = maps.Fresh(42);
		var (civilian, pirate) = AddTrafficAndPirate(map);
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(map);
		var origin = Assert.IsType<FleetTravel.AtRest>(civilian.State.Travel).Position;
		var workDock = map.DocksById[civilian.State.NextChoreDockId()];
		orchestrator.CommitSetup(new MoveAction(civilian.State.Id, civilian.State.Id, workDock.Position,
			TransitPath.FromPoints([origin, workDock.Position], [1, 1])));
		var workJourney = civilian.State.Travel;
		orchestrator.AdvanceTick();

		var bypass = Assert.IsType<FleetTravel.Journey>(civilian.State.Travel);
		Assert.NotEqual(workJourney, bypass);
		Assert.Equal(workDock.Position, bypass.Destination);
		Assert.Equal(workDock.Id, civilian.State.NextChoreDockId());
		var piratePosition = Assert.IsType<FleetTravel.AtRest>(pirate.State.Travel).Position;
		Assert.All(orchestrator.RuntimeFor(civilian.State.Id).CachedPath!.Legs,
			leg => Assert.True(RouteGeometry.PointToPolylineDistance(piratePosition, leg.Points) >= 32));
		orchestrator.AdvanceTick();
		Assert.Equal(bypass, civilian.State.Travel);
	}

	[Fact]
	public void DockedCivilianWorksNormallyButWaitsForFortyConsecutiveClearTicks()
	{
		var map = maps.Fresh(42);
		var (civilian, pirate) = AddTrafficAndPirate(map);
		var workDock = map.DocksById[civilian.State.NextChoreDockId()];
		civilian.State.Travel = new FleetTravel.AtRest(workDock.Position);
		WorkScheduler.ReserveOnArrival(map, civilian.State.Id, workDock.Id);
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(map);
		var near = pirate.State.Travel;
		var farX = workDock.Position.X < map.Width / 2 ? map.Width - 1 : 0;
		var far = new FleetTravel.AtRest(new Coord(farX, 0, workDock.Position.Z));

		orchestrator.AdvanceTicks(50);
		Assert.Equal(workDock.Id, map.DockAt(civilian.State)?.Id);
		Assert.False(WorkScheduler.HasAssignment(map, civilian.State.Id));
		Assert.NotEqual(workDock.Id, civilian.State.NextChoreDockId());

		pirate.State.Travel = far;
		orchestrator.AdvanceTicks(30);
		pirate.State.Travel = near;
		orchestrator.AdvanceTick();
		pirate.State.Travel = far;
		orchestrator.AdvanceTick();
		orchestrator.AdvanceTicks(39);
		Assert.Equal(workDock.Id, map.DockAt(civilian.State)?.Id);
		Assert.NotNull(civilian.State.CivilianDockHold);
		orchestrator.AdvanceTick();
		Assert.Null(civilian.State.CivilianDockHold);
		orchestrator.AdvanceTick();
		var nextDock = map.DocksById[civilian.State.NextChoreDockId()];
		Assert.Equal(nextDock.Position, Assert.IsType<FleetTravel.Journey>(civilian.State.Travel).Destination);
	}

	[Fact]
	public void ReloadDropsTheHoldButKeepsTheNextChore()
	{
		var map = maps.Fresh(42);
		var (civilian, pirate) = AddTrafficAndPirate(map);
		var dock = map.DocksById[civilian.State.NextChoreDockId()];
		civilian.State.Travel = new FleetTravel.AtRest(dock.Position);
		WorkScheduler.ReserveOnArrival(map, civilian.State.Id, dock.Id);
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(map);
		orchestrator.AdvanceTicks(50);
		Assert.NotNull(civilian.State.CivilianDockHold);
		var farX = dock.Position.X < map.Width / 2 ? map.Width - 1 : 0;
		pirate.State.Travel = new FleetTravel.AtRest(new Coord(farX, 0, dock.Position.Z));
		var registry = PersistenceRegistry.CreateDefault();
		var restoredMap = SaveDtoMapper.RestoreStarMap(SaveDtoMapper.CaptureStarMap(map, registry), registry);
		using var restored = StarSystemTestHarness.CreateOrchestrator(restoredMap);
		var restoredCivilian = restoredMap.StateOf(civilian.State.Id);

		Assert.Null(restoredCivilian.CivilianDockHold);
		Assert.Equal(civilian.State.NextChoreDockId(), restoredCivilian.NextChoreDockId());
		restored.AdvanceTick();
		Assert.Equal(restoredMap.DocksById[restoredCivilian.NextChoreDockId()].Position,
			Assert.IsType<FleetTravel.Journey>(restoredCivilian.Travel).Destination);
	}

	[Fact]
	public void CivilianDoesNotDivertForContractPirate()
	{
		var map = maps.Fresh(42);
		var (civilian, pirate) = AddTrafficAndPirate(map);
		pirate.State.SourceContractId = "scripted";
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(map);
		var origin = Assert.IsType<FleetTravel.AtRest>(civilian.State.Travel).Position;
		var target = map.DocksById[civilian.State.NextChoreDockId()].Position;
		orchestrator.CommitSetup(new MoveAction(civilian.State.Id, civilian.State.Id, target,
			TransitPath.FromPoints([origin, target], [1, 1])));
		var journey = civilian.State.Travel;

		orchestrator.AdvanceTick();

		Assert.Equal(journey, civilian.State.Travel);
		Assert.Null(civilian.State.CivilianDockHold);
	}

	private static (Fleet Civilian, Fleet Pirate) AddTrafficAndPirate(StarMap map)
	{
		var plan = SupplySystemPlan.Copper;
		var dock = map.DocksByPoiId[plan.StoragePoiId];
		var farDock = map.DocksByPoiId[plan.RefineryPoiId];
		var direction = dock.Position.X < map.Width / 2 ? 1 : -1;
		var origin = dock.Position + new Coord(140 * direction, 0, 0);
		var civilian = Factory.Create(new Spawn(
			"test-diverting-civilian", EType.ExportFreighter, origin, 5, 4, 120, [dock.Id, farDock.Id]));
		var pirate = Factory.Create(new Spawn(
			"test-roaming-pirate", EType.PirateFleet, dock.Position + new Coord(70 * direction, 0, 0), 5, 6, 120, [], EFaction.Pirates));
		pirate.State.SpawnerSource = EFleetSpawnerSource.RandomArea;
		map.FleetRegistry.Add(civilian);
		map.FleetRegistry.Add(pirate);
		return (civilian, pirate);
	}

	private static void AssignWork(StarMap map, Fleet unit)
	{
		var dock = map.DockAt(unit.State)!;
		map.Timeline.Schedule(
			1,
			new CompleteWorkAction(
				unit.State.Id,
				unit.State.Id,
				dock.PoiId,
				map.Timeline.Clock.Current));
	}

	private static (TrafficExecutionAgent Agent, ActionBatchSink Sink) CreateAgent(
		StarMap map,
		string actorId,
		IPathfinder? pathfinder = null)
	{
		var actorRuntimes = new ActorRuntimes<ActorRuntime>();
		actorRuntimes.For(actorId);
		var engine = new Engine<StarMap, ActorRuntime>(map, actorRuntimes);
		var sink = new ActionBatchSink();
		var agent = new TrafficExecutionAgent(
			() => engine.World,
			id => engine.ActorRuntimes.For(id),
			pathfinder ?? new StraightLinePathfinder());

		agent.Init(actorId, sink.WriterFor(actorId));
		return (agent, sink);
	}

	private sealed class StraightLinePathfinder : IPathfinder
	{
		public PathfindingResult FindPath(Coord origin, Coord destination) =>
			new PathfindingResult.Found(
				TransitPath.FromPoints([origin, destination], [1.0, 1.0]));
	}
}
