using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Areas;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Encounter;
using GrimSpace.World.StarSystem.Landmarks;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.Tutorials;
using GrimSpace.Tests.World.StarSystem;
using GrimSpace.Tests.World.StarSystem.Merchants;

namespace GrimSpace.Tests.World.StarSystem.Contracts;

[StarSystemTestSuite]
public sealed class ContractFactoryTests(StarMapFixture maps)
{
	[Fact]
	public void Create_Hunt_RegistersPendingContract()
	{
		var map = maps.Fresh(42);
		var args = CreateGeneratedHuntArgs(map);

		var contract = ContractFactory.Create(map, EContractKind.Hunt, args);

		Assert.True(map.ContractRegistry.IsPending(contract.Id));
		Assert.IsType<HuntObjective>(contract.Objective);
		Assert.False(contract.IsStoryObjective);
		Assert.Equal(
			ContractRewardCalculator.Roll(map.Seed, contract.Id, EContractKind.Hunt, args.Danger),
			contract.Terms);
	}

	[Fact]
	public void Build_Hunt_DoesNotRegister()
	{
		var map = maps.Fresh(42);
		var args = CreateGeneratedHuntArgs(map);
		const string contractId = "contract-scheduler-test";

		var contract = ContractFactory.Build(map, contractId, EContractKind.Hunt, args);

		Assert.Equal(contractId, contract.Id);
		Assert.False(map.ContractRegistry.Contains(contractId));
	}

	[Fact]
	public void Build_Hunt_SameContractId_IsDeterministic()
	{
		var map = maps.Fresh(42);
		var args = CreateGeneratedHuntArgs(map);
		const string contractId = "contract-deterministic";

		var first = (HuntObjective)ContractFactory.Build(map, contractId, EContractKind.Hunt, args).Objective;
		var second = (HuntObjective)ContractFactory.Build(map, contractId, EContractKind.Hunt, args).Objective;

		Assert.Equal(ContractFactory.SpawnGroupIdFor(contractId), first.SpawnGroups[0].GroupId);
		Assert.Equal(first.SpawnGroups[0].GroupId, second.SpawnGroups[0].GroupId);
		Assert.Equal(first.SpawnGroups[0].Spawn.Seed, second.SpawnGroups[0].Spawn.Seed);
	}

	[Theory]
	[InlineData(0.5, 1)]
	[InlineData(1.0, 1)]
	[InlineData(1.5, 2)]
	public void Build_Hunt_UsesMapDifficulty(double multiplier, int enemyCount)
	{
		var map = maps.Fresh(42);
		map.DifficultyMultiplier = multiplier;

		var contract = ContractFactory.Build(map, "difficulty-hunt", EContractKind.Hunt, CreateGeneratedHuntArgs(map));
		var objective = Assert.IsType<HuntObjective>(contract.Objective);

		Assert.Equal(enemyCount, Assert.Single(objective.SpawnGroups).Spawn.Members.Count);
	}

	[Fact]
	public void Create_Hunt_WithMismatchedArgs_Throws()
	{
		var map = maps.Fresh(42);
		var (_, _, _, operatorName) = TutorialBeatContracts.BeatBDropoff(map);
		var deliveryArgs = new DeliveryCreateArgs(
			EDangerLevel.VeryLow,
			ContractNarrative.ForDelivery("x", "y", "z"),
			PickupPoiId: map.Blueprint.SupplyPlan.StoragePoiId,
			DropoffOperatorName: operatorName);

		Assert.Throws<ArgumentException>(() =>
			ContractFactory.Create(map, EContractKind.Hunt, deliveryArgs));
	}

	[Fact]
	public void Build_BlackMarketLead_SelectsDeterministicEligibleDestination()
	{
		var map = maps.Fresh(42);
		var args = new LeadCreateArgs(
			ELeadKind.BlackMarketSale,
			new ContractNarrative("Quiet Opportunity", "A seller is available."),
			300,
			SpaceMeetingChance: 0);

		var first = ContractFactory.Build(map, "lead-deterministic", EContractKind.Lead, args);
		var second = ContractFactory.Build(map, "lead-deterministic", EContractKind.Lead, args);

		Assert.Equal(EContractCategory.Lead, first.Category);
		Assert.True(first.Terms.Payment.IsEmpty);
		var objective = Assert.IsType<BlackMarketSaleObjective>(first.Objective);
		var repeated = Assert.IsType<BlackMarketSaleObjective>(second.Objective);
		Assert.Equal(objective.Destination, repeated.Destination);
		Assert.Equal(objective.MerchantSubtype, repeated.MerchantSubtype);
		Assert.Equal(objective.DurationTicks, repeated.DurationTicks);
		Assert.Equal(objective.CoreOfferings.Count, repeated.CoreOfferings.Count);
		for (var slot = 0; slot < objective.CoreOfferings.Count; slot++)
		{
			Assert.Equal(objective.CoreOfferings[slot].Slot, repeated.CoreOfferings[slot].Slot);
			Assert.True(objective.CoreOfferings[slot].Item.Matches(repeated.CoreOfferings[slot].Item));
			Assert.Equal(objective.CoreOfferings[slot].Cost, repeated.CoreOfferings[slot].Cost);
		}

		Assert.True(objective.MerchantSubtype is EMerchantSubtype.Cores or EMerchantSubtype.BlackMarket);
		var destination = Assert.IsType<BlackMarketFacilityDestination>(objective.Destination);
		var facility = map.GetPointOfInterest(destination.PoiId)
			.GetFacility(destination.FacilityId);
		Assert.Contains(
			facility.Operators,
			facilityOperator => facilityOperator.Role == EFacilityOperatorRole.Dialog);
	}

	[Fact]
	public void Build_BlackMarketLead_RejectsDestinationWithoutDialogOperator()
	{
		var map = maps.Fresh(42);
		var poi = map.PointsOfInterest.First();
		var args = new LeadCreateArgs(
			ELeadKind.BlackMarketSale,
			new ContractNarrative("Quiet Opportunity", "A seller is available."),
			300,
			SpaceMeetingChance: 0,
			Destination: new BlackMarketFacilityDestination(
				poi.Id,
				"missing-facility"),
			MerchantSubtype: EMerchantSubtype.Pilots);

		Assert.Throws<ArgumentException>(() =>
			ContractFactory.Build(map, "lead-invalid-destination", EContractKind.Lead, args));
	}

	[Fact]
	public void Build_BlackMarketLead_SpaceMeetingIsDeterministic()
	{
		var map = maps.Fresh(42);
		var args = new LeadCreateArgs(
			ELeadKind.BlackMarketSale,
			new ContractNarrative("Quiet Opportunity", "A seller is available."),
			300,
			SpaceMeetingChance: 1);

		var first = ContractFactory.Build(map, "lead-space", EContractKind.Lead, args);
		var second = ContractFactory.Build(map, "lead-space", EContractKind.Lead, args);

		var firstMeeting = Assert.IsType<BlackMarketSpaceMeetingDestination>(
			Assert.IsType<BlackMarketSaleObjective>(first.Objective).Destination);
		var secondMeeting = Assert.IsType<BlackMarketSpaceMeetingDestination>(
			Assert.IsType<BlackMarketSaleObjective>(second.Objective).Destination);
		Assert.Equal("lead-space.meeting", firstMeeting.MeetingId);
		Assert.Equal(firstMeeting.ContactName, secondMeeting.ContactName);
		Assert.Equal(firstMeeting.SearchArea.Intel, secondMeeting.SearchArea.Intel);
		Assert.Equal(firstMeeting.SearchArea.SpawnPoints, secondMeeting.SearchArea.SpawnPoints);
		Assert.False(map.FleetRegistry.Contains(firstMeeting.MeetingId));
	}

	[Fact]
	public void Build_BlackMarketLead_WithPilotStock_AllowsExplicitPilotsSubtype()
	{
		var map = maps.Fresh(42);
		var args = new LeadCreateArgs(
			ELeadKind.BlackMarketSale,
			new ContractNarrative("Quiet Opportunity", "A seller is available."),
			300,
			SpaceMeetingChance: 0,
			MerchantSubtype: EMerchantSubtype.Pilots);

		Assert.True(ContractFactory.TryBuildLead(map, "lead-pilots", args, out var contract));
		var objective = Assert.IsType<BlackMarketSaleObjective>(contract.Objective);
		Assert.Equal(EMerchantSubtype.Pilots, objective.MerchantSubtype);
	}

	private static HuntCreateArgs CreateGeneratedHuntArgs(StarMap map)
	{
		return new HuntCreateArgs(
			new AreaPickerArgs(MapLandmarkQueries.AllIds(map), DeterministicPickMix: 1),
			EDangerLevel.VeryLow,
			ContractNarrative.ForHunt("Generated Hunt"));
	}
}
