using GrimSpace.Tutorials;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Areas;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.Tests.World.StarSystem;

namespace GrimSpace.Tests.World.StarSystem.Contracts;

[StarSystemTestSuite]
public sealed class StarterContractTests(StarMapFixture maps)
{
	[Fact]
	public void DetailsBody_LeadRewardsAddDistinctDescriptions()
	{
		var map = maps.Fresh(42);
		TutorialBeatContracts.OfferBeatA(map);
		var contract = Assert.Single(map.ContractRegistry.Pending);
		var baseline = ContractDisplay.DetailsBody(contract, map, includeThreatAssessment: false);
		var pilot = contract with
		{
			Terms = contract.Terms with { LeadReward = EMerchantSubtype.BlackMarket },
		};
		var items = contract with
		{
			Terms = contract.Terms with { LeadReward = EMerchantSubtype.Cores },
		};

		var pilotDetails = ContractDisplay.DetailsBody(pilot, map, includeThreatAssessment: false);
		var itemDetails = ContractDisplay.DetailsBody(items, map, includeThreatAssessment: false);
		Assert.StartsWith(baseline, pilotDetails);
		Assert.StartsWith(baseline, itemDetails);
		Assert.NotEqual(baseline, pilotDetails);
		Assert.NotEqual(baseline, itemDetails);
		Assert.NotEqual(pilotDetails, itemDetails);
	}

	[Fact]
	public void BeatAHunt_OfferedContractHasValidShape()
	{
		var map = maps.Fresh(42);
		TutorialBeatContracts.OfferBeatA(map);
		var plan = map.Blueprint.SupplyPlan;
		var offered = map.ContractRegistry.Pending.ToList();

		Assert.Single(offered);

		foreach (var contract in offered)
		{
			Assert.True(map.ContractRegistry.IsPending(contract.Id));
			Assert.IsType<HuntObjective>(contract.Objective);
			Assert.Equal(map.ControllingFaction, contract.IssuerFaction);
			Assert.True(contract.Terms.Payment.TryGet(ResourceId.Credits, out var credits));
			Assert.Equal(TutorialBeatContracts.BeatAHuntRewardCredits, credits);
			Assert.True(contract.IsStoryObjective);
			Assert.False(contract.AllowsDecline);

			var hunt = (HuntObjective)contract.Objective;
			Assert.Single(hunt.SpawnGroups);
			Assert.False(string.IsNullOrWhiteSpace(contract.Narrative.Title));
			Assert.False(string.IsNullOrWhiteSpace(contract.Narrative.Briefing));
			var searchArea = hunt.SpawnGroups[0].SearchArea;
			Assert.False(string.IsNullOrWhiteSpace(ContractDisplay.DetailsBody(contract, map)));
			Assert.Contains(contract.Narrative.Briefing, ContractDisplay.DetailsBody(contract, map));
			Assert.Single(searchArea.SpawnPoints);
			Assert.False(string.IsNullOrWhiteSpace(searchArea.Intel.LandmarkAId));
			Assert.False(string.IsNullOrWhiteSpace(searchArea.Intel.LandmarkBId));
			Assert.False(string.IsNullOrWhiteSpace(searchArea.Intel.LandmarkCId));
		}
	}

	[Theory]
	[InlineData(0.5)]
	[InlineData(1.5)]
	public void BeatAHunt_KeepsScriptedFleetAtAnyDifficulty(double multiplier)
	{
		var map = maps.Fresh(42);
		map.DifficultyMultiplier = multiplier;

		TutorialBeatContracts.OfferBeatA(map);

		var contract = Assert.Single(map.ContractRegistry.Pending);
		var hunt = Assert.IsType<HuntObjective>(contract.Objective);
		var spawn = Assert.Single(hunt.SpawnGroups).Spawn;
		Assert.Equal(TutorialBeatContracts.BeatAHuntMembers, spawn.Members);
		Assert.Equal(TutorialBeatContracts.BeatAHuntAggressionRating, spawn.AggressionRatingOverride);
	}
}
