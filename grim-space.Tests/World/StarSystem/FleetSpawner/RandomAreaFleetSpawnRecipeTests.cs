using GrimSpace.Tests.World.StarSystem.Traffic;
using GrimSpace.Math.Grid;
using GrimSpace.World.StarSystem.FleetSpawner;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.Tests.World.StarSystem.FleetSpawner;

[StarSystemTestSuite]
public sealed class RandomAreaFleetSpawnRecipeTests(StarMapFixture maps)
{
	[Theory]
	[InlineData(0.5, 1)]
	[InlineData(1.5, 2)]
	public void TryCreate_UsesMapDifficulty(double multiplier, int enemyCount)
	{
		var map = maps.Fresh(7);
		map.DifficultyMultiplier = multiplier;

		var created = RandomAreaFleetSpawnRecipe.TryCreate(
			map, 20, 0, new HashSet<Coord>(), 100, _ => new ActorRuntime(), out var fleet);

		Assert.True(created);
		Assert.Equal(enemyCount, fleet.Members.Count);
	}

	[Fact]
	public void FirstAmbientPirateBatchAtInitialCadence_HasZeroAggression()
	{
		var map = maps.Fresh(7);
		using var orchestrator = StarSystemTestHarness.CreateOrchestrator(map);

		for (var i = 0; i < FleetSpawnerConfig.DefaultCadenceTicks - 1; i++)
			orchestrator.AdvanceTick();

		var initialAmbientPirates = map.FleetRegistry.All
			.Where(fleet => fleet.State.SpawnerSource == EFleetSpawnerSource.RandomArea)
			.ToArray();

		Assert.Equal(FleetSpawnerConfig.DefaultRandomAreaTargetCount, initialAmbientPirates.Length);
		Assert.All(initialAmbientPirates, fleet => Assert.Equal(0, fleet.State.AggressionRating));
	}
}
