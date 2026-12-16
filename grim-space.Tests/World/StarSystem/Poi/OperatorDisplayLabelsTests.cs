using GrimSpace.World.StarSystem.Poi;

namespace GrimSpace.Tests.World.StarSystem.Poi;

[StarSystemTestSuite]
public sealed class OperatorDisplayLabelsTests
{
	[Theory]
	[InlineData(EFacilityOperatorRole.Contracts, EOperatorRoleIndicator.Contract)]
	[InlineData(EFacilityOperatorRole.StoryContact, EOperatorRoleIndicator.Contract)]
	[InlineData(EFacilityOperatorRole.HealingStation, EOperatorRoleIndicator.HealingStation)]
	[InlineData(EFacilityOperatorRole.DeliveryTurnIn, EOperatorRoleIndicator.Delivery)]
	[InlineData(EFacilityOperatorRole.Dialog, EOperatorRoleIndicator.None)]
	public void Indicator_MapsRoleToPresentation(
		EFacilityOperatorRole role,
		EOperatorRoleIndicator expected)
	{
		Assert.Equal(expected, OperatorDisplayLabels.Indicator(role));
	}
}
