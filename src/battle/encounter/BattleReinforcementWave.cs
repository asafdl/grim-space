using System.Collections.Immutable;
using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Encounter;

public readonly record struct ReinforcementArrival(string ShipId, Coord Position, Coord Fore, Coord Dorsal);

public sealed record BattleReinforcementWave(
	int Id,
	int DueTurn,
	Coord Approach,
	ImmutableArray<ReinforcementArrival> Arrivals);

internal sealed record PendingReinforcementWave(BattleReinforcementWave Wave, ImmutableArray<BattleSpawn> Spawns);
