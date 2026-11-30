using GrimSpace.World.StarSystem.Merchants;

namespace GrimSpace.World.StarSystem.Presentation.Facilities;

internal enum EMerchantPresentation
{
	PilotHiring,
	BlackMarket,
	Cores,
}

internal static class MerchantSubtypeRouting
{
	public static EMerchantPresentation PresentationFor(EMerchantSubtype subtype) =>
		subtype switch
		{
			EMerchantSubtype.Pilots => EMerchantPresentation.PilotHiring,
			EMerchantSubtype.BlackMarket => EMerchantPresentation.BlackMarket,
			EMerchantSubtype.Cores => EMerchantPresentation.Cores,
			_ => throw new ArgumentOutOfRangeException(nameof(subtype), subtype, null),
		};

}
