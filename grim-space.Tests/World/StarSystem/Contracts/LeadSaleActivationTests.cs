using GrimSpace.Core.Engine;
using GrimSpace.Core.Actions;
using GrimSpace.Run;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.Tests.World.StarSystem;

namespace GrimSpace.Tests.World.StarSystem.Contracts;

[StarSystemTestSuite]
public sealed class LeadSaleActivationTests(StarMapFixture maps)
{
	[Fact]
	public void StandaloneSale_CannotBeAcceptedOrDeclined()
	{
		var (engine, unitId, contract) = CreatePendingLead("standalone-sale", spaceMeetingChance: 0);
		var runtime = engine.ActorRuntimes.For(unitId);

		Assert.False(AcceptContractDef.Instance.IsLegal(
			new AcceptContractAction(unitId, contract.Id), engine.World, runtime));
		Assert.False(DeclineContractDef.Instance.IsLegal(
			new DeclineContractAction(unitId, contract.Id), engine.World, runtime));
	}

	[Fact]
	public void Activate_FacilitySale_HasDeadlineAndOperator()
	{
		var (engine, unitId, contract) = CreatePendingLead("lead-accept-facility", spaceMeetingChance: 0);
		var sale = (BlackMarketSaleObjective)contract.Objective;
		var destination = (BlackMarketFacilityDestination)sale.Destination;
		var acceptedAtTick = engine.World.Timeline.Clock.Current;

		ContractActionTestContext.ActivateSale(engine.World, unitId, contract.Id);

		Assert.True(engine.World.ContractRegistry.TryGetState(contract.Id, out var state));
		var lead = Assert.IsType<LeadContractState>(state);
		Assert.Equal(EContractStatus.Active, lead.Status);
		Assert.Equal(unitId, lead.HolderUnitId);
		Assert.Equal(acceptedAtTick + sale.DurationTicks, lead.DeadlineTick);
		Assert.False(string.IsNullOrEmpty(lead.DestinationOperatorName));
		var facility = engine.World.GetPointOfInterest(destination.PoiId)
			.GetFacility(destination.FacilityId);
		Assert.Contains(
			facility.Operators,
			facilityOperator =>
				facilityOperator.Role == EFacilityOperatorRole.Dialog
				&& facilityOperator.Name == lead.DestinationOperatorName);
	}

	[Fact]
	public void Activate_SpaceSale_HasNoOperator()
	{
		var (engine, unitId, contract) = CreatePendingLead("lead-accept-space", spaceMeetingChance: 1);

		ContractActionTestContext.ActivateSale(engine.World, unitId, contract.Id);

		var lead = GetLeadState(engine.World, contract.Id);
		Assert.Null(lead.DestinationOperatorName);
		Assert.IsType<BlackMarketSpaceMeetingDestination>(
			((BlackMarketSaleObjective)contract.Objective).Destination);
	}

	[Fact]
	public void Activate_FacilitySale_SelectsDeterministicOperator()
	{
		var first = CreatePendingLead("lead-deterministic-operator", spaceMeetingChance: 0);
		var second = CreatePendingLead("lead-deterministic-operator", spaceMeetingChance: 0);

		ContractActionTestContext.ActivateSale(first.Engine.World, first.UnitId, first.Contract.Id);
		ContractActionTestContext.ActivateSale(second.Engine.World, second.UnitId, second.Contract.Id);

		var firstLead = GetLeadState(first.Engine.World, first.Contract.Id);
		var secondLead = GetLeadState(second.Engine.World, second.Contract.Id);
		Assert.Equal(firstLead.DestinationOperatorName, secondLead.DestinationOperatorName);
	}

	[Fact]
	public void Activate_FacilitySale_GrantsTemporaryMerchant()
	{
		var (engine, unitId, contract) = CreatePendingLead("lead-merchant-grant", spaceMeetingChance: 0);
		var sale = (BlackMarketSaleObjective)contract.Objective;
		var destination = (BlackMarketFacilityDestination)sale.Destination;

		ContractActionTestContext.ActivateSale(engine.World, unitId, contract.Id);

		var lead = GetLeadState(engine.World, contract.Id);

		var poi = engine.World.GetPointOfInterest(destination.PoiId);
		Assert.True(poi.OperatorTemporaryRoles.TryGetAssignment(
			destination.FacilityId,
			lead.DestinationOperatorName!,
			out var assignment));
		Assert.Equal(EFacilityOperatorRole.Merchant, assignment.Role);
		Assert.Equal(sale.MerchantSubtype, assignment.MerchantSubtype);
		Assert.Contains(contract.Id, assignment.SourceIds);
		Assert.Equal(lead.DeadlineTick, assignment.AcceptsSourcesUntilTick);
	}

	[Fact]
	public void Activate_SpaceSale_SpawnsMeetingFleet()
	{
		var (engine, unitId, contract) = CreatePendingLead("lead-space-fleet", spaceMeetingChance: 1);
		var meeting = (BlackMarketSpaceMeetingDestination)
			((BlackMarketSaleObjective)contract.Objective).Destination;

		ContractActionTestContext.ActivateSale(engine.World, unitId, contract.Id);

		Assert.True(engine.World.FleetRegistry.TryGet(meeting.MeetingId, out var fleet));
		Assert.Equal(contract.Id, fleet.State.SourceContractId);
	}

	private LeadContractState GetLeadState(StarMap map, string contractId)
	{
		Assert.True(map.ContractRegistry.TryGetState(contractId, out var state));
		return Assert.IsType<LeadContractState>(state);
	}

	private (Engine<StarMap, ActorRuntime> Engine, string UnitId, Contract Contract)
		CreatePendingLead(string contractId, double spaceMeetingChance)
	{
		var map = maps.Fresh(42);
		var contract = ContractFactory.Build(
			map,
			contractId,
			EContractKind.Lead,
			new LeadCreateArgs(
				ELeadKind.BlackMarketSale,
				new ContractNarrative("Quiet Opportunity", "A seller is available."),
				300,
				spaceMeetingChance));
		Assert.True(map.ContractRegistry.TryAdd(contract));
		var unitId = map.FleetRegistry.All.First().State.Id;
		var runtimes = new ActorRuntimes<ActorRuntime>();
		runtimes.For(unitId);
		var engine = new Engine<StarMap, ActorRuntime>(map, runtimes);
		return (engine, unitId, contract);
	}
}
