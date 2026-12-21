using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.Contracts.Encounter;
using GrimSpace.World.StarSystem.Encounter;

namespace GrimSpace.Tests.World.StarSystem.Contracts.Encounter;

[StarSystemTestSuite]
public sealed class EncounterBudgetRollerTests
{
	[Fact]
	public void Roll_SameSeed_ProducesSameShips()
	{
		var first = EncounterBudgetRoller.Roll(42, "contract-a", "hunt-encounter", EDangerLevel.Moderate);
		var second = EncounterBudgetRoller.Roll(42, "contract-a", "hunt-encounter", EDangerLevel.Moderate);

		Assert.Equal(first, second);
	}

	[Fact]
	public void Roll_DifferentSeeds_CanDiffer()
	{
		var a = EncounterBudgetRoller.Roll(1, "contract-a", "hunt-encounter", EDangerLevel.High);
		var b = EncounterBudgetRoller.Roll(2, "contract-a", "hunt-encounter", EDangerLevel.High);

		Assert.NotEqual(a, b);
	}

	[Theory]
	[InlineData(EDangerLevel.VeryLow)]
	[InlineData(EDangerLevel.Low)]
	[InlineData(EDangerLevel.Moderate)]
	[InlineData(EDangerLevel.High)]
	[InlineData(EDangerLevel.VeryHigh)]
	public void Roll_RespectsPowerBudget(EDangerLevel danger)
	{
		for (var seed = 0; seed < 50; seed++)
		{
			var ships = EncounterBudgetRoller.Roll(seed, "budget-test", "hunt-encounter", danger);
			var total = ships.Sum(ship =>
				ShipPowerCatalog.All
					.First(entry => entry.Chassis == ship.Chassis && entry.Tier == ship.GearTier)
					.Power);

			Assert.InRange(total, 1, EncounterPowerCatalog.EncounterPowerBudget(danger));
		}
	}

	[Theory]
	[InlineData(EDangerLevel.VeryLow, 0.5, 1)]
	[InlineData(EDangerLevel.VeryLow, 1.5, 2)]
	[InlineData(EDangerLevel.Low, 0.5, 1)]
	[InlineData(EDangerLevel.Low, 1.0, 2)]
	[InlineData(EDangerLevel.Low, 1.5, 3)]
	[InlineData(EDangerLevel.Moderate, 0.5, 4)]
	[InlineData(EDangerLevel.Moderate, 1.5, 11)]
	public void Roll_ScalesAndRoundsPowerBudget(EDangerLevel danger, double multiplier, int expectedBudget)
	{
		var totals = Enumerable.Range(0, 100)
			.Select(seed => EncounterBudgetRoller.Roll(seed, "scaled-budget", "hunt-encounter", danger, multiplier)
				.Sum(ship => ShipPowerCatalog.PowerFor(ship.Chassis, ship.GearTier)))
			.ToArray();

		Assert.All(totals, total => Assert.InRange(total, 1, expectedBudget));
		Assert.Contains(expectedBudget, totals);
	}

	[Theory]
	[InlineData(EDangerLevel.VeryLow, 1)]
	[InlineData(EDangerLevel.Low, 2)]
	public void Roll_EarlyEncounters_UseBuzzInsteadOfMiners(EDangerLevel danger, int expectedCount)
	{
		for (var seed = 0; seed < 50; seed++)
		{
			var ships = EncounterBudgetRoller.Roll(seed, "early-game", "hunt-encounter", danger);

			Assert.Equal(expectedCount, ships.Count);
			Assert.All(ships, ship => Assert.Equal((EType.Buzz, EShipGearTier.T0), ship));
		}
	}

	[Fact]
	public void Roll_Moderate_PrefersMoreCheapEnemiesThanUniform()
	{
		const int mapSeed = 42;
		const string scope = "hunt-encounter";
		const int rolls = 200;
		var biasedCount = 0;
		var biasedHeavyMiners = 0;
		var uniformHeavyMiners = 0;
		for (var i = 0; i < rolls; i++)
		{
			var contractId = $"c{i}";
			var biased = EncounterBudgetRoller.Roll(mapSeed, contractId, scope, EDangerLevel.Moderate);
			var uniform = EncounterBudgetRoller.Roll(
				mapSeed,
				contractId,
				scope,
				EDangerLevel.Moderate,
				cheapBiasExponent: 0);
			biasedCount += biased.Count;
			if (HasTier2Miner(biased))
				biasedHeavyMiners++;
			if (HasTier2Miner(uniform))
				uniformHeavyMiners++;
		}

		Assert.True(biasedCount / (double)rolls >= 3);
		Assert.True(biasedHeavyMiners < uniformHeavyMiners);
	}

	[Fact]
	public void Roll_VeryHigh_SpendsBudgetBeyondSixShips()
	{
		const EDangerLevel danger = EDangerLevel.VeryHigh;
		var ships = EncounterBudgetRoller.Roll(42, "c2", "hunt-encounter", danger);

		Assert.Equal(7, ships.Count);
		Assert.Equal(EncounterPowerCatalog.EncounterPowerBudget(danger),
			ships.Sum(ship => ShipPowerCatalog.PowerFor(ship.Chassis, ship.GearTier)));
	}

	private static bool HasTier2Miner(IReadOnlyList<(EType Chassis, EShipGearTier GearTier)> ships) =>
		ships.Any(ship => ship.Chassis == EType.RepurposedMiner && ship.GearTier >= EShipGearTier.T2);
}
