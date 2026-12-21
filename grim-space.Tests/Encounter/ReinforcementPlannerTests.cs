using GrimSpace.Battle.Encounter.Generation;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Encounter;

[BattleTestSuite]
public sealed class ReinforcementPlannerTests
{
	[Fact]
	public void KeepsSmallRosterTogether()
	{
		var roster = Swarm(12);
		var plan = ReinforcementPlanner.Plan(roster, 42);
		Assert.Empty(plan.Waves);
		Assert.Equal(roster.Select(e => e.ShipId), plan.Opening);
	}

	[Fact]
	public void RejectsSingleShipOpeningEvenWhenPowerFits()
	{
		ShipSpawnDeclaration[] roster =
		[
			new("carrier", EType.Carrier),
			new("a", EType.Gunship),
			new("b", EType.Buzz),
		];
		Assert.Empty(ReinforcementPlanner.Plan(roster, 42).Waves);
	}

	[Fact]
	public void SplitsThirtyPowerIntoMainForceAndTwoSupplementaryWaves()
	{
		var roster = Enumerable.Range(0, 5)
			.Select(i => new ShipSpawnDeclaration($"miner-{i}", EType.RepurposedMiner, EShipGearTier.T2))
			.ToArray();
		var plan = ReinforcementPlanner.Plan(roster, 42);
		Assert.Equal(3, plan.Opening.Count);
		Assert.Equal([1, 1], plan.Waves.Select(w => w.Count));
	}

	[Fact]
	public void UsesGearTierAndAvoidsLeavingATokenWave()
	{
		ShipSpawnDeclaration[] enemies =
		[
			new("carrier", EType.Carrier),
			new("miner", EType.RepurposedMiner, EShipGearTier.T3),
			new("other", EType.RepurposedMiner, EShipGearTier.T3),
			new("gooper", EType.IndustrialGooper),
		];
		var plan = ReinforcementPlanner.Plan(enemies, 42);
		Assert.Contains("carrier", plan.Opening);
		Assert.Contains("gooper", plan.Opening);
		Assert.Single(Assert.Single(plan.Waves));
		Assert.Equal(enemies.Select(e => e.ShipId).Order(), plan.Opening.Concat(plan.Waves.Single()).Order());
	}

	[Fact]
	public void LargeSwarmProducesRepeatableGroupsWithoutLosingOrDuplicatingShips()
	{
		var roster = Swarm(64);
		var plan = ReinforcementPlanner.Plan(roster, 42);
		var repeat = ReinforcementPlanner.Plan(roster, 42);
		Assert.InRange(plan.Opening.Count, 39, 48);
		Assert.All(plan.Waves, wave => Assert.InRange(wave.Count, 8, 19));
		var deployed = plan.Opening.Concat(plan.Waves.SelectMany(w => w));
		Assert.Equal(roster.Select(e => e.ShipId).Order(), deployed.Order());
		Assert.Equal(deployed, repeat.Opening.Concat(repeat.Waves.SelectMany(w => w)));
	}

	private static ShipSpawnDeclaration[] Swarm(int count) =>
		Enumerable.Range(0, count).Select(i => new ShipSpawnDeclaration($"buzz-{i}", EType.Buzz)).ToArray();
}
