using System.Collections.Immutable;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Log;
using GrimSpace.Math;
using GrimSpace.Math.Grid;
using GrimSpace.Math.Routes;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.FleetSpawner;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.World.StarSystem.Vision;

namespace GrimSpace.World.StarSystem.Agents;

public sealed class PatrolPlanner
{
	private const int MinimumJourneyTicks = 2;
	private const int WaypointsPerRoute = 4;
	private const int FleeRadius = 80;
	private const int PatrolClearance = 32;
	private const int EscapeDistance = 48;
	private const int EscapeCooldownTicks = 8;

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

	public IReadOnlyList<IAction> Plan(string actorId)
	{
		var world = _world();
		var runtime = _runtimeFor(actorId);
		var fleet = world.FleetRegistry.FleetOf(actorId);
		var state = fleet.State;

		if (state.RoutePatrol is { } routePatrol)
		{
			if (world.DockAt(state) is not { } currentDock)
				return [];

			foreach (var dockId in RoutePatrolDestinations(
				world, state.Id, currentDock.Id, routePatrol.PreviousDockId, routePatrol.CompletedLegs))
			{
				var destination = world.DocksById[dockId].Position;
				if (_pathfinder.FindPath(currentDock.Position, destination) is not PathfindingResult.Found found)
					continue;

				var leg = new MoveAction(actorId, actorId, destination, found.Path);
				return MoveDef.Instance.IsLegal(leg, world, runtime) ? [leg] : [];
			}

			GameLog.Log($"[star-map] patrol '{actorId}' has no reachable route from dock '{currentDock.Id}'.");
			return [];
		}

		if (state.PatrolRadius <= 0)
			return [];

		var threats = VisiblePatrolPositions(world, state);
		if (threats.Length > 0)
		{
			var origin = state.PositionAt(world, runtime.CachedPath, 0).Position;
			var distance = threats.Min(threat => RouteGeometry.Distance(origin, threat));
			if (distance <= FleeRadius)
			{
				var escape = PlanEscape(world, state, runtime, origin, threats, distance);
				return escape is null ? [] : [escape, new BeginActionCooldownAction(actorId, EscapeCooldownTicks)];
			}
		}

		if (state.Travel is not FleetTravel.AtRest { Position: var routeStart })
			return [];

		var legStart = routeStart;
		var routeLegs = new List<TransitLeg>();
		for (var waypointIndex = 0; waypointIndex < WaypointsPerRoute; waypointIndex++)
		{
			var leg = PlanLeg(
				state,
				world,
				legStart,
				world.Timeline.Clock.Current + waypointIndex,
				threats);
			if (leg is null)
			{
				if (threats.Length == 0)
					return [];
				break;
			}

			routeLegs.AddRange(leg.Value.Path.Legs);
			legStart = leg.Value.Destination;
		}

		if (routeLegs.Count == 0)
			return [];

		var route = new TransitPath(routeLegs.ToImmutableArray());
		var move = new MoveAction(actorId, actorId, legStart, route);
		return MoveDef.Instance.IsLegal(move, world, runtime) ? [move] : [];
	}

	private Coord[] VisiblePatrolPositions(StarMap world, State pirate)
	{
		if (pirate is not
			{
				Type: EType.PirateFleet,
				Faction: Factions.EFaction.Pirates,
				SpawnerSource: EFleetSpawnerSource.RandomArea,
				SourceContractId: null,
				PursuitDirective: null,
				CurrentEngagement: null,
				TravelTarget.IsActive: false,
			})
			return [];

		return world.FleetRegistry.All
			.Select(fleet => fleet.State)
			.Where(state => state.Faction == Factions.EFaction.TheOptimality
				&& state.RoutePatrol is not null
				&& world.DockAt(state) is null
				&& FleetVisionQueries.CanSee(world, pirate.Id, state.Id, _runtimeFor, 0f))
			.Select(state => state.PositionAt(world, _runtimeFor(state.Id).CachedPath, 0).Position)
			.ToArray();
	}

	private MoveAction? PlanEscape(
		StarMap world,
		State pirate,
		ActorRuntime runtime,
		Coord origin,
		Coord[] threats,
		double currentDistance)
	{
		var destinations =
			from dx in new[] { -1, 0, 1 }
			from dz in new[] { -1, 0, 1 }
			where dx != 0 || dz != 0
			let step = dx != 0 && dz != 0 ? 34 : EscapeDistance
			let destination = origin + new Coord(dx * step, 0, dz * step)
			where world.IsInBounds(destination) && !world.DocksByPosition.ContainsKey(destination)
			let distance = threats.Min(threat => RouteGeometry.Distance(destination, threat))
			where distance > currentDistance
			orderby distance descending
			select destination;

		foreach (var destination in destinations)
		{
			if (_pathfinder.FindPath(origin, destination) is not PathfindingResult.Found found)
				continue;

			var next = found.Path.SampleAtElapsed(1, pirate.SpeedPerTick).Position;
			if (threats.Min(threat => RouteGeometry.Distance(next, threat)) <= currentDistance)
				continue;

			var escape = new MoveAction(pirate.Id, pirate.Id, destination, found.Path);
			if (MoveDef.Instance.IsLegal(escape, world, runtime))
				return escape;
		}

		return null;
	}

	private (Coord Destination, TransitPath Path)? PlanLeg(
		State state,
		StarMap world,
		Coord origin,
		int selectionTick,
		Coord[] threats)
	{
		foreach (var destination in PatrolDestinations(state, world, origin, selectionTick))
		{
			if (threats.Any(threat => RouteGeometry.Distance(destination, threat)
				< System.Math.Min(PatrolClearance, RouteGeometry.Distance(origin, threat))))
				continue;
			if (_pathfinder.FindPath(origin, destination)
				is not PathfindingResult.Found found)
				continue;
			if (found.Path.DurationTicks(state.SpeedPerTick) < MinimumJourneyTicks)
				continue;
			if (threats.Any(threat => found.Path.Legs.Any(leg =>
				RouteGeometry.PointToPolylineDistance(threat, leg.Points)
				< System.Math.Min(PatrolClearance, RouteGeometry.Distance(origin, threat)))))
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
