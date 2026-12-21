using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Encounter.Generation;
using GrimSpace.Battle.Player;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Encounter;

[BattleTestSuite]
public sealed class ReinforcementPlacementTests
{
	private static readonly Coord Center = new(10, 10, 10);

	[Fact]
	public void FiveMinersKeepTheirPartitionAndAvoidTheOpeningAxis()
	{
		var miners = Enumerable.Range(0, 5)
			.Select(i => new ShipSpawnDeclaration($"miner-{i}", EType.RepurposedMiner, EShipGearTier.T2))
			.ToArray();
		var plan = ReinforcementPlanner.Plan(miners, 42);
		Assert.Equal(3, plan.Opening.Count);
		Coord[] axes = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];
		foreach (var axis in axes.Concat(axes.Select(a => -a)))
		{
			var roster = Roster(axis);
			var waves = DeploymentPlacement.ForReinforcements(roster, plan, [], 42, 20);
			var repeat = DeploymentPlacement.ForReinforcements(roster, plan, [], 42, 20);
			Assert.Equal([5, 7], waves.Select(w => w.DueTurn));
			Assert.Equal(2, waves.Select(w => w.Id).Distinct().Count());
			var occupied = roster.Select(s => s.Position).ToHashSet();
			for (var i = 0; i < waves.Count; i++)
			{
				var wave = waves[i];
				var arrival = Assert.Single(wave.Arrivals);
				Assert.Equal(Assert.Single(plan.Waves[i]), arrival.ShipId);
				Assert.Equal(arrival, Assert.Single(repeat[i].Arrivals));
				Assert.NotEqual(axis, wave.Approach);
				Assert.Equal(-wave.Approach, arrival.Fore);
				Assert.Equal(0, Coord.Dot(arrival.Fore, arrival.Dorsal));
				Assert.True(Coord.Dot(arrival.Position - Center, wave.Approach) > 0);
				Assert.True(occupied.Add(arrival.Position));
				Assert.InRange(arrival.Position.X, 0, 19);
				Assert.InRange(arrival.Position.Y, 0, 19);
				Assert.InRange(arrival.Position.Z, 0, 19);
			}
		}
	}

	[Fact]
	public void WaveSpreadsAcrossItsApproachWithSeededVariation()
	{
		var roster = Roster(Coord.Up);
		var plan = new ReinforcementPlan(["miner-0", "miner-1"], [["miner-2", "miner-3", "miner-4"]]);
		var distances = new HashSet<int>();
		foreach (var seed in Enumerable.Range(0, 12))
		{
			var wave = Assert.Single(DeploymentPlacement.ForReinforcements(roster, plan, [], seed, 20));
			var repeat = Assert.Single(DeploymentPlacement.ForReinforcements(roster, plan, [], seed, 20));
			Assert.Equal(wave.Arrivals.AsEnumerable(), repeat.Arrivals);
			foreach (var (arrival, index) in wave.Arrivals.Select((ship, index) => (ship, index)))
			{
				Assert.Equal(9, Coord.Dot(arrival.Position - Center, wave.Approach));
				foreach (var other in wave.Arrivals.Take(index))
				{
					var distance = arrival.Position.ChebyshevDistanceTo(other.Position);
					Assert.True(distance >= 4);
					distances.Add(distance);
				}
			}
		}
		Assert.True(distances.Count > 1);
	}

	[Fact]
	public void GroupAvoidsBlockedCellsAndOtherArrivals()
	{
		var roster = Roster(Coord.Up);
		var plan = new ReinforcementPlan(["miner-0", "miner-1", "miner-2"], [["miner-3", "miner-4"]]);
		var original = Assert.Single(DeploymentPlacement.ForReinforcements(roster, plan, [], 7, 20));
		var blocked = original.Arrivals.Select(a => a.Position).ToHashSet();
		var hazard = new BattleHazardSpawn { Origin = blocked.First(), Cells = blocked };
		var wave = Assert.Single(DeploymentPlacement.ForReinforcements(roster, plan, [hazard], 7, 20));
		Assert.Equal(2, wave.Arrivals.Select(a => a.Position).Distinct().Count());
		Assert.All(wave.Arrivals, arrival => Assert.DoesNotContain(arrival.Position, blocked));
	}

	[Fact]
	public void WaveRelaxesSpacingWhenOnlyAdjacentEdgeCellsAreFree()
	{
		var roster = Roster(Coord.Up);
		var plan = new ReinforcementPlan(["miner-0", "miner-1", "miner-2"], [["miner-3", "miner-4"]]);
		var original = Assert.Single(DeploymentPlacement.ForReinforcements(roster, plan, [], 7, 20));
		var direction = original.Approach;
		var dorsal = original.Arrivals[0].Dorsal;
		var lateral = Coord.Cross(dorsal, direction);
		var anchor = Center + direction * 9;
		var free = new HashSet<Coord> { anchor, anchor + lateral };
		var grid = new GrimSpace.Math.Grid.Grid(20, 20, 20);
		var blocked = (from x in Enumerable.Range(-10, 21)
			from y in Enumerable.Range(-10, 21)
			let cell = anchor + lateral * x + dorsal * y
			where grid.IsInBounds(cell) && !free.Contains(cell)
			select cell).ToHashSet();
		var hazard = new BattleHazardSpawn { Origin = anchor - lateral, Cells = blocked };
		var wave = Assert.Single(DeploymentPlacement.ForReinforcements(roster, plan, [hazard], 7, 20));

		Assert.Equal(2, wave.Arrivals.Length);
		Assert.True(free.SetEquals(wave.Arrivals.Select(arrival => arrival.Position)));
	}

	[Fact]
	public void RequiresExactlyOneAssignmentPerEnemy()
	{
		var roster = Roster(Coord.Up);
		var ids = roster.Skip(1).Select(s => s.Ship.Id).ToArray();
		Assert.Empty(DeploymentPlacement.ForReinforcements(roster, new(ids, []), [], 7, 20));
		foreach (var invalid in new ReinforcementPlan[]
		{
			new(ids[..4], []), new(ids, [[ids[0]]]), new(ids[..4], [["unknown"]]), new(ids, [["player"]])
		})
			Assert.Throws<ArgumentException>(() => DeploymentPlacement.ForReinforcements(roster, invalid, [], 7, 20));
	}

	private static BattleSpawn[] Roster(Coord axis) =>
	[
		BattleSpawnTestKit.Create("player", EType.Fighter, ETeam.Player, Center, new UserExecutionAgent()),
		.. Enumerable.Range(0, 5).Select(i => BattleSpawnTestKit.Create(
			$"miner-{i}", EType.RepurposedMiner, ETeam.Enemy, Center + axis * (i + 1), new AiController())),
	];
}
