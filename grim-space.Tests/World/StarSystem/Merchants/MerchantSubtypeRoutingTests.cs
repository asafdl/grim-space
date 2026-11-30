using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Presentation.Facilities;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class MerchantSubtypeRoutingTests
{
	[Fact]
	public void PresentationFor_RoutesSpecializedSheet()
	{
		Assert.Equal(
			EMerchantPresentation.PilotHiring,
			MerchantSubtypeRouting.PresentationFor(EMerchantSubtype.Pilots));
		Assert.Equal(
			EMerchantPresentation.BlackMarket,
			MerchantSubtypeRouting.PresentationFor(EMerchantSubtype.BlackMarket));
		Assert.Equal(EMerchantPresentation.Cores,
			MerchantSubtypeRouting.PresentationFor(EMerchantSubtype.Cores));
	}
}
