using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Math.Routes;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.World.StarSystem.Vision;

namespace GrimSpace.World.StarSystem.Agents;

public sealed class TrafficExecutionAgent : ExecutionAgent<StarMap, ActorRuntime>
{
	private const int PirateClearance = 32;
	private const int BypassOffset = 48;

	private readonly Func<StarMap> _world;
	private readonly Func<string, ActorRuntime> _runtimeFor;
	private readonly IPathfinder _pathfinder;

	public TrafficExecutionAgent(
		Func<StarMap> world,
		Func<string, ActorRuntime> runtimeFor,
		IPathfinder pathfinder)
	{
		_world = world;
		_runtimeFor = runtimeFor;
		_pathfinder = pathfinder;
	}

	public void PlanAndPublish()
	{
		if (!_canWork || _actorId is null)
			return;

		ClearBatchInFlight();
		var actions = PlanFromLiveState();
		if (actions.Count == 0)
			return;

		Publish(actions);
	}

	private IReadOnlyList<IAction> PlanFromLiveState()
	{
		var unitId = _actorId!;
		var world = _world();
		var runtime = _runtimeFor(unitId);
		var state = world.FleetRegistry.FleetOf(unitId).State;
		var dock = world.DockAt(state);

		if (state.ChoreDockIds.Count == 0)
			return [];

		if (state.CanShelterFromPirates)
		{
			var pirates = VisiblePirates(world, unitId);
			if (dock is not null && (pirates.Length > 0 || state.CivilianDockHold is not null))
			{
				var shelter = new ShelterAtDockAction(unitId, pirates.Length > 0);
				return ShelterAtDockDef.Instance.IsLegal(shelter, world, runtime) ? [shelter] : [];
			}

			if (pirates.Length > 0
				&& state.Travel is FleetTravel.Journey journey
				&& !WorkScheduler.HasAssignment(world, unitId)
				&& PlanBypass(world, state, runtime, journey, pirates) is { } bypass)
				return [bypass];
		}

		if (dock is null)
			return [];

		var destinationDockId = state.NextChoreDockId();
		var origin = dock.Position;
		var destination = world.DocksById[destinationDockId].Position;
		var result = _pathfinder.FindPath(origin, destination);
		if (result is not PathfindingResult.Found found)
			return [];

		var move = new MoveAction(unitId, unitId, destination, found.Path);
		return MoveDef.Instance.IsLegal(move, world, runtime) ? [move] : [];
	}

	private Coord[] VisiblePirates(StarMap world, string observerId) =>
		world.FleetRegistry.All.Where(fleet => fleet.State.IsRoamingPirate
			&& world.DockAt(fleet.State) is null
			&& FleetVisionQueries.CanSee(world, observerId, fleet.State.Id, _runtimeFor, 0f))
			.OrderBy(fleet => fleet.State.Id, StringComparer.Ordinal)
			.Select(fleet => fleet.State.PositionAt(world, _runtimeFor(fleet.State.Id).CachedPath, 0).Position)
			.ToArray();

	private MoveAction? PlanBypass(
		StarMap world, State state, ActorRuntime runtime, FleetTravel.Journey journey, Coord[] pirates)
	{
		var path = runtime.CachedPath
			?? throw new InvalidOperationException($"Fleet '{state.Id}' is in transit without a cached path.");
		var sample = path.SampleContinuousAtElapsed(world.Timeline.Clock.Current - journey.StartTick, state.SpeedPerTick);
		var origin = sample.Route.ToRoundedCoord().Position;
		var destination = world.DocksById[state.NextChoreDockId()].Position;
		if (origin == destination)
			return null;

		double Clearance(Coord pirate) => System.Math.Min(PirateClearance,
			System.Math.Min(RouteGeometry.Distance(origin, pirate), RouteGeometry.Distance(destination, pirate)));

		var remaining = path.RemainingPoints(sample)
			.Select(point => new Coord((int)System.Math.Round(point.X), 0, (int)System.Math.Round(point.Z)))
			.ToArray();
		var blocking = pirates.Where(pirate => RouteGeometry.PointToPolylineDistance(pirate, remaining) + 0.001 < Clearance(pirate))
			.OrderBy(pirate => RouteGeometry.Distance(origin, pirate))
			.Select(pirate => (Coord?)pirate)
			.FirstOrDefault();
		if (blocking is not { } obstacle)
			return null;

		var (x, z) = RouteGeometry.UnitVector(destination.X - origin.X, destination.Z - origin.Z);
		var offset = new Coord((int)System.Math.Round(-z * BypassOffset), 0, (int)System.Math.Round(x * BypassOffset));
		TransitPath? best = null;
		foreach (var waypoint in new[] { obstacle + offset, obstacle - offset })
		{
			if (!world.IsInBounds(waypoint) || waypoint == origin || waypoint == destination
				|| _pathfinder.FindPath(origin, waypoint) is not PathfindingResult.Found outward
				|| _pathfinder.FindPath(waypoint, destination) is not PathfindingResult.Found onward)
				continue;

			var candidate = new TransitPath(outward.Path.Legs.AddRange(onward.Path.Legs));
			if (pirates.Any(pirate => candidate.Legs.Any(leg =>
				RouteGeometry.PointToPolylineDistance(pirate, leg.Points) + 0.001 < Clearance(pirate))))
				continue;

			if (best is null || candidate.TicksRequired(state.SpeedPerTick) < best.TicksRequired(state.SpeedPerTick))
				best = candidate;
		}

		if (best is null)
			return null;
		var move = new MoveAction(state.Id, state.Id, destination, best);
		return MoveDef.Instance.IsLegal(move, world, runtime) ? move : null;
	}
}
