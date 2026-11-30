using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.Tests.World.StarSystem;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class MerchantSubtypeStockTests(StarMapFixture maps)
{
	[Fact]
	public void HasOffers_PilotAndCoreSalesAreAvailable()
	{
		var map = maps.Fresh(42);

		Assert.Throws<ArgumentOutOfRangeException>(() => MerchantSubtypeStock.HasOffers(map, (EMerchantSubtype)0));
		Assert.True(MerchantSubtypeStock.HasOffers(map, EMerchantSubtype.Pilots));
		Assert.True(MerchantSubtypeStock.HasOffers(map, EMerchantSubtype.BlackMarket));
		Assert.True(MerchantSubtypeStock.HasOffers(map, EMerchantSubtype.Cores));
	}
}
