using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Encounter.Generation;

/// <summary>
/// Entry point for encounter hazards: runs tactical placement passes around the engagement,
/// then fills the arena with asteroids, or places hazards around a supplied asteroid layout.
/// </summary>
public static class HazardPlacement
{
	private const int AsteroidFieldMargin = 2;

	private static readonly IHazardPlacementPass[] Passes =
		[
			new GravityWellPlacement(),
			new SingleCellHazardPlacement(EBattleHazardKind.CryoPlume, required: true, count: 10),
			new SingleCellHazardPlacement(EBattleHazardKind.IonStorm, required: true, count: 10),
			new SingleCellHazardPlacement(EBattleHazardKind.AsteroidBelt, required: true, count: 30),
		];

	public static IReadOnlyList<BattleHazardSpawn> Generate(
		int seed,
		int gridSize,
		IReadOnlyList<BattleSpawn> spawns,
		IReadOnlyList<BattleHazardSpawn>? fixedAsteroids = null)
	{
		var context = new HazardPlacementContext
		{
			Rng = new Random(seed),
			GridSize = gridSize,
			Spawns = spawns,
		};
		if (fixedAsteroids is not null)
		{
			foreach (var asteroid in fixedAsteroids)
				context.Claim(asteroid);
		}
		foreach (var pass in Passes)
			pass.Place(context);

		if (fixedAsteroids is not null)
			return context.Placed;

		var reserved = AsteroidFieldReservations.PlayerCorridors(spawns);
		reserved.UnionWith(context.ClaimedCells);
		var center = gridSize / 2;
		var asteroids = AsteroidFieldGenerator.Generate(new AsteroidFieldConfig
		{
			Seed = seed,
			GridSize = gridSize,
			UnitPositions = spawns.Select(spawn => spawn.Position).ToArray(),
			RegionCenter = new Coord(center, center, center),
			RegionHalfExtent = center - AsteroidFieldMargin,
			RegionMargin = AsteroidFieldMargin,
			TargetCount = 32,
			ReservedCells = reserved,
		});

		return [.. context.Placed, .. asteroids];
	}
}
