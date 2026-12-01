using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Encounter.Generation;
using GrimSpace.Math.Grid;

namespace GrimSpace.Tests.Encounter;

[BattleTestSuite]
public sealed class AsteroidFieldGeneratorTests
{
	[Fact]
	public void Generate_ProducesLargeAsteroidsAndCompactVolumesWithinFieldAndClearOfUnits()
	{
		var unit = new Coord(32, 32, 32);
		var config = new AsteroidFieldConfig
		{
			Seed = 42,
			GridSize = 64,
			RegionCenter = new Coord(32, 32, 32),
			RegionHalfExtent = 30,
			TargetCount = 128,
			UnitPositions = [unit],
		};

		var hazards = AsteroidFieldGenerator.Generate(config);

		Assert.NotEmpty(hazards);
		Assert.InRange(hazards.Count(hazard => hazard.Cells.Count > 64), 3, 5);
		Assert.Contains(hazards, hazard => hazard.Cells.Count == 27);
		Assert.Contains(hazards, hazard => hazard.Cells.Count == 64);
		var bounds = new List<(Coord Min, Coord Max)>();
		foreach (var hazard in hazards)
		{
			Assert.Contains(hazard.Origin, hazard.Cells);
			var xs = hazard.Cells.Select(cell => cell.X).Distinct().Order().ToArray();
			var ys = hazard.Cells.Select(cell => cell.Y).Distinct().Order().ToArray();
			var zs = hazard.Cells.Select(cell => cell.Z).Distinct().Order().ToArray();
			if (hazard.Cells.Count > 64)
			{
				Assert.InRange(System.Math.Max(xs.Length, System.Math.Max(ys.Length, zs.Length)), 12, 15);
				Assert.InRange(System.Math.Min(xs.Length, System.Math.Min(ys.Length, zs.Length)), 5, 7);
			}
			else
			{
				Assert.Equal(xs.Length, ys.Length);
				Assert.Equal(xs.Length, zs.Length);
				Assert.InRange(xs.Length, 1, 4);
			}
			Assert.Equal(xs.Length * ys.Length * zs.Length, hazard.Cells.Count);
			bounds.Add((new Coord(xs[0], ys[0], zs[0]), new Coord(xs[^1], ys[^1], zs[^1])));
			Assert.All(hazard.Cells, cell =>
			{
				Assert.InRange(cell.X, config.RegionMargin, config.GridSize - config.RegionMargin - 1);
				Assert.InRange(cell.Y, config.RegionMargin, config.GridSize - config.RegionMargin - 1);
				Assert.InRange(cell.Z, config.RegionMargin, config.GridSize - config.RegionMargin - 1);
				Assert.True(System.Math.Max(
					System.Math.Max(System.Math.Abs(cell.X - unit.X), System.Math.Abs(cell.Y - unit.Y)),
					System.Math.Abs(cell.Z - unit.Z)) > config.UnitClearance);
			});
		}
		for (var i = 0; i < hazards.Count; i++)
		for (var j = i + 1; j < hazards.Count; j++)
		{
			var a = bounds[i];
			var b = bounds[j];
			Assert.True(a.Max.X + config.AsteroidGap < b.Min.X
				|| b.Max.X + config.AsteroidGap < a.Min.X
				|| a.Max.Y + config.AsteroidGap < b.Min.Y
				|| b.Max.Y + config.AsteroidGap < a.Min.Y
				|| a.Max.Z + config.AsteroidGap < b.Min.Z
				|| b.Max.Z + config.AsteroidGap < a.Min.Z);
		}
	}

	[Fact]
	public void Generate_UsesThreeToFiveLargeAsteroidsAcrossSeeds()
	{
		for (var seed = 0; seed < 16; seed++)
		{
			var hazards = AsteroidFieldGenerator.Generate(new AsteroidFieldConfig
			{
				Seed = seed, GridSize = 64, RegionCenter = new Coord(32, 32, 32),
				RegionHalfExtent = 30, TargetCount = 128,
			});
			Assert.InRange(hazards.Count(hazard => hazard.Cells.Count > 64), 3, 5);
		}
	}

	[Fact]
	public void DevDefault_ReservesPlayerCorridorFromAsteroids()
	{
		for (var seed = 0; seed < 32; seed++)
		{
			var encounter = BattleEncounter.DevDefault(seed);
			var player = encounter.Spawns[0];
			var reserved = AsteroidFieldReservations.PlayerCorridor(player);
			Assert.All(encounter.WorldHazards.Where(hazard => hazard.Kind == EBattleHazardKind.Asteroid), hazard =>
				Assert.DoesNotContain(hazard.Cells, cell => reserved.Contains(cell)));
		}
	}

	[Fact]
	public void DevAsteroidTerrain_ProducesSubstantialBlockingRocksWithoutOverlappingSpawnsOrHazards()
	{
		for (var seed = 0; seed < 16; seed++)
		{
			var encounter = BattleEncounter.DevDefault(seed, asteroidTerrain: true);
			var asteroids = encounter.WorldHazards
				.Where(hazard => hazard.Kind == EBattleHazardKind.Asteroid).ToArray();
			Assert.Equal(13, asteroids.Length);
			Assert.InRange(asteroids.Sum(asteroid => asteroid.Cells.Count), 4000, 4800);
			Assert.Contains(asteroids, asteroid => asteroid.Cells.Any(cell => cell.Y == 10 && cell.Z < 10));
			Assert.Contains(asteroids, asteroid => asteroid.Cells.Any(cell => cell.Y == 10 && cell.Z > 10));
			var occupied = new HashSet<Coord>();
			foreach (var asteroid in asteroids)
			{
				var dimensions = new[]
				{
					asteroid.Cells.Max(cell => cell.X) - asteroid.Cells.Min(cell => cell.X) + 1,
					asteroid.Cells.Max(cell => cell.Y) - asteroid.Cells.Min(cell => cell.Y) + 1,
					asteroid.Cells.Max(cell => cell.Z) - asteroid.Cells.Min(cell => cell.Z) + 1,
				};
				Assert.True(dimensions.Max() <= dimensions.Min() * 2,
					"Terrain asteroids should be chunky boulders, not thin wall slabs.");
				var nonUnit = asteroid.CreateNonUnit(BattleTestFixture.Grid(BattleEncounter.DefaultGridSize));
				Assert.True(asteroid.Cells.SetEquals(nonUnit.MovementBlockingCells));
				Assert.True(asteroid.Cells.SetEquals(nonUnit.AbilityBlockingCells));
				Assert.All(asteroid.Cells, cell =>
				{
					Assert.True(occupied.Add(cell));
					Assert.All(encounter.Spawns, spawn =>
						Assert.True(cell.ChebyshevDistanceTo(spawn.Position) > 2));
				});
			}
			Assert.All(encounter.WorldHazards.Where(hazard => hazard.Kind != EBattleHazardKind.Asteroid),
				hazard => Assert.DoesNotContain(hazard.Cells, occupied.Contains));
		}
	}

	[Fact]
	public void DevAsteroidTerrain_KeepsTheFreeVolumeConnectedAndProvidesRoomToManeuverAtSpawns()
	{
		var encounter = BattleEncounter.DevDefault(42, asteroidTerrain: true);
		var grid = BattleTestFixture.Grid(BattleEncounter.DefaultGridSize);
		var occupied = encounter.WorldHazards
			.Where(hazard => hazard.Kind == EBattleHazardKind.Asteroid)
			.SelectMany(hazard => hazard.Cells).ToHashSet();
		var reached = new HashSet<Coord> { encounter.Spawns[0].Position };
		var pending = new Queue<Coord>(reached);
		Coord[] directions =
		[
			new(1, 0, 0), new(-1, 0, 0),
			new(0, 1, 0), new(0, -1, 0),
			new(0, 0, 1), new(0, 0, -1),
		];
		while (pending.TryDequeue(out var cell))
		{
			foreach (var direction in directions)
			{
				var next = cell + direction;
				if (grid.IsInBounds(next) && !occupied.Contains(next) && reached.Add(next))
					pending.Enqueue(next);
			}
		}

		Assert.Equal(grid.Width * grid.Height * grid.Depth - occupied.Count, reached.Count);
		Assert.All(encounter.Spawns, spawn =>
			Assert.All(directions, direction => Assert.Contains(spawn.Position + direction, reached)));
		Assert.All(Enumerable.Range(4, 12), x => Assert.Contains(new Coord(x, 10, 10), reached));
	}

	[Fact]
	public void DevAsteroidTerrain_UsesTheSameRockLayoutAcrossSeeds()
	{
		var first = BattleEncounter.DevDefault(0, asteroidTerrain: true).WorldHazards
			.Where(hazard => hazard.Kind == EBattleHazardKind.Asteroid)
			.SelectMany(hazard => hazard.Cells).ToHashSet();
		var second = BattleEncounter.DevDefault(17, asteroidTerrain: true).WorldHazards
			.Where(hazard => hazard.Kind == EBattleHazardKind.Asteroid)
			.SelectMany(hazard => hazard.Cells).ToHashSet();

		Assert.True(first.SetEquals(second));
	}

	[Fact]
	public void Generate_SameSeedProducesSameVolumes()
	{
		var config = new AsteroidFieldConfig
		{
			Seed = 119, GridSize = 64, RegionCenter = new Coord(32, 32, 32),
			RegionHalfExtent = 30, TargetCount = 128,
		};
		var first = AsteroidFieldGenerator.Generate(config);
		var second = AsteroidFieldGenerator.Generate(config);

		Assert.Equal(first.Count, second.Count);
		for (var i = 0; i < first.Count; i++)
		{
			Assert.Equal(first[i].Origin, second[i].Origin);
			Assert.True(first[i].Cells.ToHashSet().SetEquals(second[i].Cells));
		}
	}
}
