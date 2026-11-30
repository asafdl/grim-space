using GrimSpace.Battle.Objectives;
using GrimSpace.Math;
using GrimSpace.Run;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Tests.Run;

[IntegrationTestSuite]
public sealed class LootCatalogTests
{
	[Theory]
	[InlineData(EType.Buzz, EShipGearTier.T0, 50)]
	[InlineData(EType.RepurposedMiner, EShipGearTier.T0, 150)]
	[InlineData(EType.RepurposedMiner, EShipGearTier.T1, 200)]
	[InlineData(EType.RepurposedMiner, EShipGearTier.T2, 300)]
	[InlineData(EType.RepurposedMiner, EShipGearTier.T3, 500)]
	[InlineData(EType.IndustrialGooper, EShipGearTier.T0, 150)]
	[InlineData(EType.Gunship, EShipGearTier.T0, 150)]
	[InlineData(EType.Carrier, EShipGearTier.T0, 550)]
	public void For_DestroyedEnemy_GrantsScrapProportionalToPower(
		EType chassis,
		EShipGearTier tier,
		int baseScrap)
	{
		var outcome = new BattleOutcome(
			"test-battle",
			EBattleResult.Win,
			[OutcomeTestKit.Handoff("enemy-0", chassis, 0, tier)]);
		var result = LootCatalog.For(outcome);
		var roll = Assert.Single(result.Rolls);

		Assert.Equal("enemy-0", roll.TacticalUnitId);
		Assert.Equal(chassis, roll.Kind);
		Assert.True(roll.Awarded.TryGet(ResourceId.ScrapAlloy, out var scrap));
		Assert.InRange(scrap, baseScrap * 8 / 10, baseScrap * 12 / 10);
		Assert.True(result.Total.TryGet(ResourceId.ScrapAlloy, out var total));
		Assert.Equal(scrap, total);
	}

	[Fact]
	public void For_MultipleDestroyedRepurposedMiners_SumsSalvage()
	{
		var result = LootCatalog.For(OutcomeWithDestroyedRepurposedMiners("repurposed-miner-0", "repurposed-miner-1", "repurposed-miner-2"));

		Assert.Equal(3, result.Rolls.Count);
		var expectedTotal = 0;
		foreach (var roll in result.Rolls)
		{
			Assert.True(roll.Awarded.TryGet(ResourceId.ScrapAlloy, out var scrap));
			Assert.InRange(scrap, 120, 180);
			expectedTotal += scrap;
		}

		Assert.True(result.Total.TryGet(ResourceId.ScrapAlloy, out var total));
		Assert.Equal(expectedTotal, total);
	}

	[Fact]
	public void For_SurvivingRepurposedMiner_YieldsEmptyLoot()
	{
		var outcome = new BattleOutcome(
			"test-battle",
			EBattleResult.Ongoing,
			[OutcomeTestKit.Handoff("repurposed-miner-0", EType.RepurposedMiner, 1)]);

		var result = LootCatalog.For(outcome);

		Assert.Empty(result.Rolls);
		Assert.True(result.Total.IsEmpty);
	}

	[Fact]
	public void For_PlayerCasualty_YieldsEmptyLoot()
	{
		var outcome = new BattleOutcome(
			"test-battle",
			EBattleResult.Ongoing,
			[OutcomeTestKit.Handoff("player-ship", EType.Fighter, 0)]);

		var result = LootCatalog.For(outcome);

		Assert.Empty(result.Rolls);
		Assert.True(result.Total.IsEmpty);
	}

	[Fact]
	public void SalvageFromShip_VariesFinalAmountWithinTwentyPercentAndPreservesSeed()
	{
		var amounts = new HashSet<int>();
		for (ulong seed = 0; seed < 50; seed++)
		{
			var loot = LootCatalog.SalvageFromShip(EType.RepurposedMiner, EShipGearTier.T0, new StableRandom(seed));
			var repeated = LootCatalog.SalvageFromShip(EType.RepurposedMiner, EShipGearTier.T0, new StableRandom(seed));

			Assert.Equal(loot, repeated);
			Assert.True(loot.TryGet(ResourceId.ScrapAlloy, out var scrap));
			Assert.InRange(scrap, 120, 180);
			Assert.False(loot.TryGet(ResourceId.IndustrialCore, out _));
			amounts.Add(scrap);
		}

		Assert.True(amounts.Count > 1);
		Assert.Contains(amounts, amount => amount % 3 != 0);
	}

	[Fact]
	public void SalvageFromShip_PowerAbove10_CanDropIndustrialCore()
	{
		var carrier = new ShipPowerLevel(EType.Carrier, EShipGearTier.T0, 11);
		var foundCore = false;
		for (ulong seed = 0; seed < 500; seed++)
		{
			var loot = LootCatalog.SalvageFromShip(carrier, new StableRandom(seed));
			if (loot.TryGet(ResourceId.IndustrialCore, out _))
				foundCore = true;
		}

		Assert.True(foundCore);
	}

	[Fact]
	public void SalvageFromShip_PowerAtMost10_NeverDropsIndustrialCore()
	{
		var repurposedMiner = new ShipPowerLevel(EType.RepurposedMiner, EShipGearTier.T3, 10);
		for (ulong seed = 0; seed < 200; seed++)
		{
			var loot = LootCatalog.SalvageFromShip(repurposedMiner, new StableRandom(seed));
			Assert.False(loot.TryGet(ResourceId.IndustrialCore, out _));
		}
	}

	[Fact]
	public void For_DestroyedTorpedo_YieldsEmptyLoot()
	{
		var outcome = new BattleOutcome(
			"test-battle",
			EBattleResult.Win,
			[OutcomeTestKit.Handoff("torpedo-1", EType.VoidBomb, 0)]);

		var result = LootCatalog.For(outcome);

		Assert.Empty(result.Rolls);
		Assert.True(result.Total.IsEmpty);
	}

	private static BattleOutcome OutcomeWithDestroyedRepurposedMiners(params string[] repurposedMinerIds) =>
		new(
			"test-battle",
			EBattleResult.Win,
			[.. repurposedMinerIds.Select(id => OutcomeTestKit.Handoff(id, EType.RepurposedMiner, 0))]);
}
