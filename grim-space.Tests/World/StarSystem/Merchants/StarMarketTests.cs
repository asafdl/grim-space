using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class StarMarketTests
{
	[Fact]
	public void Seed_IncludesHealingListings()
	{
		var market = StarMarketSeed.Create();

		Assert.Contains(market.MerchantListings, listing => listing.Id == "healing.repair_hull");
		Assert.Contains(market.MerchantListings, listing =>
			listing.Pricing.Kind == MerchantListingPricingKind.ShieldRechargePerPoint);
	}

	[Fact]
	public void GeneratedMap_HasOneGlobalMarket()
	{
		var map = StarMap.Create(42);

		Assert.NotNull(map.Market);
		Assert.True(map.Market.MerchantListings.Count > 0);
	}

	[Fact]
	public void Fork_IsolatesListingCurrentPrices()
	{
		var map = StarMap.Create(42);
		var fork = map.Fork();
		var listing = fork.Market.MerchantListings.First(candidate =>
			candidate.Id == "healing.repair_hull");
		listing.SetPricing(MerchantListingPricing.Fixed(ResourceBundle.Of(ResourceId.Credits, 1)));

		var original = map.Market.MerchantListings.First(candidate =>
			candidate.Id == "healing.repair_hull");
		Assert.NotEqual(original.Pricing.FixedCost, listing.Pricing.FixedCost);
	}

	[Theory]
	[InlineData(EType.Fighter, EShipGearTier.T1)]
	[InlineData(EType.Fighter, EShipGearTier.T2)]
	[InlineData(EType.RepurposedMiner, EShipGearTier.T1)]
	[InlineData(EType.RepurposedMiner, EShipGearTier.T2)]
	public void HigherGearTier_HasStrongerLoadoutThanT0(EType chassis, EShipGearTier tier)
	{
		var baseline = ShipCatalog.LoadoutForTier(chassis, EShipGearTier.T0, rollSeed: 17);
		var upgraded = ShipCatalog.LoadoutForTier(chassis, tier, rollSeed: 17);

		Assert.True(
			ShipLoadoutGearTier.FromLoadout(upgraded, chassis)
			> ShipLoadoutGearTier.FromLoadout(baseline, chassis));
	}
}
