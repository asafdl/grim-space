using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Units;

public sealed class ShipPowerCatalogTests
{
	[Fact]
	public void TryGet_RequiresAnExactChassisAndTierEntry()
	{
		Assert.True(ShipPowerCatalog.TryGet(EType.RepurposedMiner, EShipGearTier.T3, out var level));
		Assert.Equal(new ShipPowerLevel(EType.RepurposedMiner, EShipGearTier.T3, 10), level);

		Assert.False(ShipPowerCatalog.TryGet(EType.Fighter, EShipGearTier.T1, out _));
		Assert.False(ShipPowerCatalog.TryGet(EType.VoidBomb, EShipGearTier.T0, out _));
		Assert.Equal(0, ShipPowerCatalog.PowerFor(EType.Fighter, EShipGearTier.T1));
	}
}
