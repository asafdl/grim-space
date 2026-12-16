using GrimSpace.Pilots;

namespace GrimSpace.Tests.Pilots;

[IntegrationTestSuite]
public sealed class PilotBackgroundCatalogTests
{
	[Fact]
	public void Get_ThrowsForUnknownBackground()
	{
		Assert.Throws<KeyNotFoundException>(() =>
			PilotBackgroundCatalog.Get((EPilotBackgroundId)999));
	}

	[Fact]
	public void All_EnumeratesRegisteredBackgrounds()
	{
		var backgrounds = PilotBackgroundCatalog.All.ToArray();

		Assert.Equal(11, backgrounds.Length);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.ScrapDrone);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.OptimalityEnforcer);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.CorporateSlave);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.PodRacer);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.AsteroidSurfer);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.SynthSinger);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.RetiredMachineManager);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.CyberJunkie);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.HydraulicAbuser);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.BeanCounter);
		Assert.Contains(backgrounds, background => background.Id == EPilotBackgroundId.GearPsycho);
	}

	[Fact]
	public void ScrapDrone_GrantsBattleAndStrategicCapabilities()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.ScrapDrone);

		Assert.Equal(
			[
				EPilotCapabilityId.ScrapDroneSwarmDamageBonus,
				EPilotCapabilityId.MinorScrapRewardBonus,
			],
			definition.CapabilityIds);
	}

	[Fact]
	public void OptimalityEnforcer_GrantsFactionContractCapability()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.OptimalityEnforcer);

		Assert.Equal(
			[EPilotCapabilityId.OptimalityContractCreditBonus],
			definition.CapabilityIds);
	}

	[Fact]
	public void CorporateSlave_GrantsInitiativePenalty()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.CorporateSlave);

		Assert.Equal([EPilotCapabilityId.InitiativePenalty], definition.CapabilityIds);
	}

	[Fact]
	public void PodRacer_GrantsHeatGainBonus()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.PodRacer);

		Assert.Equal([EPilotCapabilityId.HeatGainBonus], definition.CapabilityIds);
	}

	[Fact]
	public void AsteroidSurfer_GrantsDamageTradeoffCapabilities()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.AsteroidSurfer);

		Assert.Equal(
			[
				EPilotCapabilityId.OutgoingDamageBonus,
				EPilotCapabilityId.IncreasedHullDamageTaken,
			],
			definition.CapabilityIds);
	}

	[Fact]
	public void SynthSinger_GrantsHeatGainAndCapacityBonuses()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.SynthSinger);

		Assert.Equal(
			[
				EPilotCapabilityId.HeatGainBonus,
				EPilotCapabilityId.HeatCapacityBonus,
			],
			definition.CapabilityIds);
	}

	[Fact]
	public void RetiredMachineManager_GrantsSpawnedAllyDamageBonus()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.RetiredMachineManager);

		Assert.Equal([EPilotCapabilityId.SpawnedAllyDamageBonus], definition.CapabilityIds);
	}

	[Fact]
	public void CyberJunkie_GrantsXpAndHeatGainBonuses()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.CyberJunkie);

		Assert.Equal(
			[
				EPilotCapabilityId.ExperienceGainBonus,
				EPilotCapabilityId.HeatGainBonus,
			],
			definition.CapabilityIds);
	}

	[Fact]
	public void HydraulicAbuser_GrantsDamageResistance()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.HydraulicAbuser);

		Assert.Equal([EPilotCapabilityId.DamageResistance], definition.CapabilityIds);
	}

	[Fact]
	public void BeanCounter_GrantsFleetSalaryDiscountAndBaseHullPenalty()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.BeanCounter);

		Assert.Equal(
			[
				EPilotCapabilityId.FleetSalaryDiscount,
				EPilotCapabilityId.BaseHullPenalty,
			],
			definition.CapabilityIds);
	}

	[Fact]
	public void GearPsycho_GrantsHazardPayDiscount()
	{
		var definition = PilotBackgroundCatalog.Get(EPilotBackgroundId.GearPsycho);

		Assert.Equal([EPilotCapabilityId.HazardPayDiscount], definition.CapabilityIds);
	}

	[Fact]
	public void Roll_ReturnsRegisteredBackground()
	{
		var definition = PilotBackgroundCatalog.Roll(new Random(42));

		Assert.Contains(PilotBackgroundCatalog.All, background => background.Id == definition.Id);
	}
}
