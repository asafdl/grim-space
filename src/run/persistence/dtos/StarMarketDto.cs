using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Run.Persistence;

public sealed record StarMarketDto(IReadOnlyList<MerchantListingDto> MerchantListings);

public sealed record MerchantListingDto(
	string Id,
	EMerchantCatalog Catalog,
	MerchantCatalog.Kind? OfferingKind,
	MerchantListingPricingKind PricingKind,
	ResourceBundle FixedCost,
	int ShieldRechargeCreditsPerPoint);
