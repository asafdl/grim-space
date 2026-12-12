using System.Collections.Immutable;
using GrimSpace.Core.Log;
using GrimSpace.Math;
using GrimSpace.Math.Grid;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Agents;

public sealed class PatrolPlanner
{
	private const int MinimumJourneyTicks = 2;
	private const int WaypointsPerRoute = 4;

	private readonly Func<StarMap> _world;
	private readonly Func<string, ActorRuntime> _runtimeFor;
	private readonly IPathfinder _pathfinder;

	public PatrolPlanner(
		Func<StarMap> world,
		Func<string, ActorRuntime> runtimeFor,
		IPathfinder pathfinder)
	{
		_world = world;
		_runtimeFor = runtimeFor;
		_pathfinder = pathfinder;
	}

	public MoveAction? Plan(string actorId)
	{
		var world = _world();
		var runtime = _runtimeFor(actorId);
		var fleet = world.FleetRegistry.FleetOf(actorId);
		var state = fleet.State;

		if (state.RoutePatrol is { } routePatrol)
		{
			if (world.DockAt(state) is not { } currentDock)
				return null;

			foreach (var dockId in RoutePatrolDestinations(
				world, state.Id, currentDock.Id, routePatrol.PreviousDockId, routePatrol.CompletedLegs))
			{
				var destination = world.DocksById[dockId].Position;
				if (_pathfinder.FindPath(currentDock.Position, destination) is not PathfindingResult.Found found)
					continue;

				var leg = new MoveAction(actorId, actorId, destination, found.Path);
				return MoveDef.Instance.IsLegal(leg, world, runtime) ? leg : null;
			}

			GameLog.Log($"[star-map] patrol '{actorId}' has no reachable route from dock '{currentDock.Id}'.");
			return null;
		}

		if (state.PatrolRadius <= 0
			|| state.Travel is not FleetTravel.AtRest { Position: var routeStart })
			return null;

		var legStart = routeStart;
		var routeLegs = new List<TransitLeg>();
		for (var waypointIndex = 0; waypointIndex < WaypointsPerRoute; waypointIndex++)
		{
			var leg = PlanLeg(
				state,
				world,
				legStart,
				world.Timeline.Clock.Current + waypointIndex);
			if (leg is null)
				return null;

			routeLegs.AddRange(leg.Value.Path.Legs);
			legStart = leg.Value.Destination;
		}

		var route = new TransitPath(routeLegs.ToImmutableArray());
		var move = new MoveAction(actorId, actorId, legStart, route);
		return MoveDef.Instance.IsLegal(move, world, runtime) ? move : null;
	}

	private (Coord Destination, TransitPath Path)? PlanLeg(
		State state,
		StarMap world,
		Coord origin,
		int selectionTick)
	{
		foreach (var destination in PatrolDestinations(state, world, origin, selectionTick))
		{
			if (_pathfinder.FindPath(origin, destination)
				is not PathfindingResult.Found found)
				continue;
			if (found.Path.DurationTicks(state.SpeedPerTick) < MinimumJourneyTicks)
				continue;

			return (destination, found.Path);
		}

		return null;
	}

	internal static IEnumerable<Coord> PatrolDestinations(
		State state,
		StarMap world,
		Coord current,
		int tick)
	{
		var radius = state.PatrolRadius;
		var candidates = Coord.OffsetsInCube(radius)
			.Where(offset =>
				offset.Y == 0
				&& offset.X * offset.X + offset.Z * offset.Z <= radius * radius)
			.Select(offset => state.PatrolOrigin + offset)
			.Where(destination =>
			{
				var displacement = destination - current;
				return 16 * (displacement.X * displacement.X + displacement.Z * displacement.Z)
					>= 9 * radius * radius;
			})
			.Where(destination => !world.DocksByPosition.ContainsKey(destination))
			.ToArray();
		if (candidates.Length == 0)
			yield break;

		var hash = 17;
		foreach (var character in state.Id)
			hash = unchecked(hash * 31 + character);

		var start = (int)(unchecked((uint)(hash + tick)) % (uint)candidates.Length);
		for (var i = 0; i < candidates.Length; i++)
			yield return candidates[(start + i) % candidates.Length];
	}

	internal static IEnumerable<string> RoutePatrolDestinations(
		StarMap world,
		string fleetId,
		string currentDockId,
		string? previousDockId,
		int completedLegs)
	{
		var destinations = world.RoutesById.Values
			.Select(route => route.DockAId == currentDockId ? route.DockBId
				: route.DockBId == currentDockId ? route.DockAId
				: null)
			.OfType<string>()
			.Distinct(StringComparer.Ordinal)
			.OrderBy(destination => destination == previousDockId)
			.ThenBy(destination => destination, StringComparer.Ordinal)
			.ToArray();
		if (destinations.Length == 0)
			yield break;

		var canReverse = destinations[^1] == previousDockId;
		var forwardCount = destinations.Length - (canReverse ? 1 : 0);
		var random = new StableRandom(StableSeedMixer.From(world.Seed)
			.Add("route-patrol")
			.Add(fleetId)
			.Add(completedLegs)
			.Value);
		var first = (int)(random.NextDouble() * forwardCount);
		for (var i = 0; i < forwardCount; i++)
			yield return destinations[(first + i) % forwardCount];

		if (canReverse)
			yield return destinations[^1];
	}
}
