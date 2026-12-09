using GrimSpace.Math.Grid;
using GrimSpace.Run.Persistence;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.FleetSpawner;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Tests.World.StarSystem.Traffic;

namespace GrimSpace.Tests.World.StarSystem.FleetSpawner;

[StarSystemTestSuite]
public sealed class FleetSpawnerQueriesTests(StarMapFixture maps)
{
	[Fact]
	public void DueForExpiry_SkipsFleetsWithPursuitDirective()
	{
		var map = maps.Fresh(7);
		const int tick = 100;
		var fleet = StarSystemTestHarness.CreatePirateFleet("pirate-pursuit", new Coord(4, 4, 4), map.ControllingFaction);
		fleet.State.SpawnerSource = EFleetSpawnerSource.RandomArea;
		fleet.State.FleetSpawnerExpiresAtTick = tick - 1;
		fleet.State.PursuitDirective = new FleetPursuitDirective("contract-1", "player-1");
		map.FleetRegistry.Add(fleet);

		Assert.Empty(FleetSpawnerQueries.DueForExpiry(
			map,
			EFleetSpawnerSource.RandomArea,
			tick,
			_ => new ActorRuntime()));
	}

	[Fact]
	public void CountTowardTarget_IncludesExpiredFleetInPursuit()
	{
		var map = maps.Fresh(7);
		const int tick = 100;
		var fleet = StarSystemTestHarness.CreatePirateFleet("pirate-count", new Coord(2, 2, 2), map.ControllingFaction);
		fleet.State.SpawnerSource = EFleetSpawnerSource.RandomArea;
		fleet.State.FleetSpawnerExpiresAtTick = tick - 1;
		fleet.State.PursuitDirective = new FleetPursuitDirective("contract-1", "player-1");
		map.FleetRegistry.Add(fleet);

		Assert.Equal(1, FleetSpawnerQueries.CountTowardTarget(
			map,
			EFleetSpawnerSource.RandomArea,
			tick,
			_ => new ActorRuntime()));
	}

	[Fact]
	public void DueForExpiry_SkipsFleetThatCanSeeThePlayer_ThenIncludesItOnceThePlayerLeaves()
	{
		var map = maps.Fresh(7);
		const int tick = 100;
		AddPlayer(map, new Coord(0, 0, 0));
		var fleet = ExpiredPirate(map, "pirate-vision", new Coord(10, 0, 0), tick);

		Assert.Empty(FleetSpawnerQueries.DueForExpiry(map, EFleetSpawnerSource.RandomArea, tick, Runtime));

		map.FleetRegistry.FleetOf(PlayerId).State.Travel = new FleetTravel.AtRest(new Coord(400, 0, 0));

		Assert.Equal([fleet.State.Id], FleetSpawnerQueries.DueForExpiry(
			map,
			EFleetSpawnerSource.RandomArea,
			tick,
			Runtime));
	}

	[Fact]
	public void CountTowardTarget_IncludesExpiredFleetWhileItCanSeeThePlayer()
	{
		var map = maps.Fresh(7);
		const int tick = 100;
		AddPlayer(map, new Coord(0, 0, 0));
		ExpiredPirate(map, "pirate-vision", new Coord(10, 0, 0), tick);

		Assert.Equal(1, FleetSpawnerQueries.CountTowardTarget(
			map,
			EFleetSpawnerSource.RandomArea,
			tick,
			Runtime));

		map.FleetRegistry.FleetOf(PlayerId).State.Travel = new FleetTravel.AtRest(new Coord(400, 0, 0));

		Assert.Equal(0, FleetSpawnerQueries.CountTowardTarget(
			map,
			EFleetSpawnerSource.RandomArea,
			tick,
			Runtime));
	}

	[Fact]
	public void Expire_LeavesFleetThatCanSeeThePlayer()
	{
		var map = maps.Fresh(7);
		const int tick = 100;
		map.Timeline.Clock.Set(tick);
		AddPlayer(map, new Coord(0, 0, 0));
		var fleet = ExpiredPirate(map, "pirate-vision", new Coord(10, 0, 0), tick);
		var effect = new ExpireRandomAreaSpawnerFleetsEffect(tick, Runtime);

		effect.Apply(map, new ActorRuntime(), "fleet-spawner");

		Assert.True(map.FleetRegistry.Contains(fleet.State.Id));
	}

	[Fact]
	public void IsOccupied_KeepsExpiredFleetWhileDespawnIsBlocked()
	{
		var map = maps.Fresh(7);
		const int tick = 100;
		map.Timeline.Clock.Set(tick);
		var pirateCoord = OpenCoord(map);
		AddPlayer(map, new Coord(pirateCoord.X + 10, 0, pirateCoord.Z));
		ExpiredPirate(map, "pirate-vision", pirateCoord, tick);

		Assert.True(OccupancyRules.IsOccupied(map, pirateCoord, runtimeFor: Runtime));

		map.FleetRegistry.FleetOf(PlayerId).State.Travel = new FleetTravel.AtRest(new Coord(400, 0, 0));

		Assert.False(OccupancyRules.IsOccupied(map, pirateCoord, runtimeFor: Runtime));
	}

	private const string PlayerId = "player-vision";

	private static ActorRuntime Runtime(string _) => new();

	private static Coord OpenCoord(StarMap map)
	{
		for (var x = 0; x < map.Width; x += 17)
		{
			for (var z = 0; z < map.Width; z += 17)
			{
				var coord = new Coord(x, 0, z);
				if (!OccupancyRules.IsOccupied(map, coord))
					return coord;
			}
		}

		throw new InvalidOperationException("No open coord.");
	}

	private static void AddPlayer(StarMap map, Coord coord) =>
		map.FleetRegistry.Add(Factory.Create(new Spawn(
			PlayerId,
			EType.PlayerFleet,
			coord,
			UnitDefaults.SpeedPerTick(EType.PlayerFleet),
			UnitDefaults.EngageRadius(EType.PlayerFleet),
			UnitDefaults.VisionRadius(EType.PlayerFleet),
			[],
			EFaction.Player)));

	private static Fleet ExpiredPirate(StarMap map, string id, Coord coord, int tick)
	{
		var fleet = StarSystemTestHarness.CreatePirateFleet(id, coord, EFaction.Pirates);
		fleet.State.SpawnerSource = EFleetSpawnerSource.RandomArea;
		fleet.State.FleetSpawnerExpiresAtTick = tick - 1;
		map.FleetRegistry.Add(fleet);
		return fleet;
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsFleetPursuitDirective()
	{
		var map = maps.Fresh(3);
		var fleet = map.FleetRegistry.All.First();
		fleet.State.PursuitDirective = new FleetPursuitDirective("delivery-1", "player-fleet");
		var registry = PersistenceRegistry.CreateDefault();

		var restored = SaveDtoMapper.RestoreStarMap(
			SaveDtoMapper.CaptureStarMap(map, registry),
			registry);
		var restoredFleet = restored.FleetRegistry.FleetOf(fleet.State.Id);

		Assert.NotNull(restoredFleet.State.PursuitDirective);
		Assert.Equal("delivery-1", restoredFleet.State.PursuitDirective.ContractId);
		Assert.Equal("player-fleet", restoredFleet.State.PursuitDirective.TargetFleetId);
	}
}
