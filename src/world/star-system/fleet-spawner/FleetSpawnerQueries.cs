using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.World.StarSystem.Vision;

namespace GrimSpace.World.StarSystem.FleetSpawner;

public static class FleetSpawnerQueries
{
	public static int CountTowardTarget(
		StarMap map,
		EFleetSpawnerSource source,
		int tick,
		Func<string, ActorRuntime>? runtimeFor) =>
		map.FleetRegistry.All.Count(fleet =>
			fleet.State.SpawnerSource == source
			&& (fleet.State.FleetSpawnerExpiresAtTick > tick
				|| (fleet.State.FleetSpawnerExpiresAtTick <= tick
					&& IsDespawnBlocked(map, fleet, runtimeFor))));

	public static IReadOnlyList<string> DueForExpiry(
		StarMap map,
		EFleetSpawnerSource source,
		int tick,
		Func<string, ActorRuntime>? runtimeFor) =>
		map.FleetRegistry.All
			.Where(fleet =>
				fleet.State.SpawnerSource == source
				&& fleet.State.FleetSpawnerExpiresAtTick <= tick
				&& !IsDespawnBlocked(map, fleet, runtimeFor))
			.Select(fleet => fleet.State.Id)
			.ToArray();

	public static bool IsDespawnBlocked(
		StarMap map,
		Fleet fleet,
		Func<string, ActorRuntime>? runtimeFor)
	{
		if (fleet.State.CurrentEngagement is not null || fleet.State.PursuitDirective is not null)
			return true;

		if (runtimeFor is null)
			return false;

		var player = map.FleetRegistry.All.FirstOrDefault(candidate =>
			candidate.State.Type == EType.PlayerFleet);
		return player is not null
			&& FleetVisionQueries.CanSee(map, fleet.State.Id, player.State.Id, runtimeFor, 0f);
	}
}
