using GrimSpace.Pilots;
using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Presentation.Facilities;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class PilotHireDisplayTests
{
	[Fact]
	public void SalaryAmount_UsesLevelAdjustedSalary()
	{
		var profile = new PilotRecruitProfile(
			"Rin",
			"pilot_01",
			EPilotBackgroundId.PodRacer,
			claimedLevel: 3,
			baseSalaryCredits: 60);

		Assert.Equal(
			StrategicEconomyConfig.SalaryFor(60, 3),
			PilotHireDisplay.SalaryAmount(profile));
	}

	[Fact]
	public void ShouldShowRecruitedQuirkIcon_ShowsRegisteredQuirks()
	{
		Assert.False(PilotHireDisplay.ShouldShowRecruitedQuirkIcon(
			null,
			EPilotQuirkPolarity.Positive));
		Assert.True(PilotHireDisplay.ShouldShowRecruitedQuirkIcon(
			EPilotQuirkId.Charismatic,
			EPilotQuirkPolarity.Positive));
		Assert.True(PilotHireDisplay.ShouldShowRecruitedQuirkIcon(
			EPilotQuirkId.NeuroDrugAddict,
			EPilotQuirkPolarity.Negative));
		Assert.False(PilotHireDisplay.ShouldShowRecruitedQuirkIcon(
			EPilotQuirkId.Charismatic,
			EPilotQuirkPolarity.Negative));
	}
}
