using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.World.StarSystem.Merchants;

public static class StarMarketSeed
{
	public const int HullRepairCreditCost = 10;
	public const int HullRepairScrapCost = 10;
	public const int ShieldRechargeCreditsPerPoint = 5;
	public const int PilotHireCreditCost = 75;
	public const int FuelPurchaseCreditCost = StrategicEconomyConfig.FuelPurchaseCreditCost;
	public const int FuelPurchaseAmount = StrategicEconomyConfig.FuelPurchaseAmount;

	public static StarMarket Create()
	{
		var merchantListings = new List<MerchantListing>();
		merchantListings.Add(new MerchantListing(
			"healing.repair_hull",
			EMerchantCatalog.Healing,
			new MerchantCatalog.Offering(MerchantCatalog.Kind.RepairHull),
			MerchantListingPricing.Fixed(ResourceBundle.Create(
				(ResourceId.Credits, HullRepairCreditCost),
				(ResourceId.ScrapAlloy, HullRepairScrapCost)))));

		merchantListings.Add(new MerchantListing(
			"healing.shield_recharge_per_point",
			EMerchantCatalog.Healing,
			offering: null,
			MerchantListingPricing.ShieldRecharge(ShieldRechargeCreditsPerPoint)));

		merchantListings.Add(new MerchantListing(
			"healing.buy_fuel",
			EMerchantCatalog.Healing,
			new MerchantCatalog.Offering(MerchantCatalog.Kind.BuyFuel),
			MerchantListingPricing.Fixed(ResourceBundle.Of(
				ResourceId.Credits,
				FuelPurchaseCreditCost))));

		return new StarMarket(merchantListings);
	}
}
