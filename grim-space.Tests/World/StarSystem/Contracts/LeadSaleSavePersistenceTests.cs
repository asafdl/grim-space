using GrimSpace.Core.Engine;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.Units.Specs;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Contracts.Generation;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.Tests.World.StarSystem.Contracts;
using GrimSpace.Tests.World.StarSystem.Merchants;
using GrimSpace.Tests.World.StarSystem.Traffic;

namespace GrimSpace.Tests.World.StarSystem.Contracts;

[StarSystemTestSuite]
public sealed class LeadSaleSavePersistenceTests
{
	[Theory]
	[InlineData(EMerchantSubtype.BlackMarket)]
	[InlineData(EMerchantSubtype.Cores)]
	public void CompleteContract_GrantsActiveLeadAndPayment(EMerchantSubtype subtype)
	{
		using var engine = CreateCompletableContract(subtype, out var source);
		var tick = engine.Tick;
		var beforeCredits = engine.World.PlayerResources.GetBalance(ResourceId.Credits);
		var action = new CompleteContractAction(
			State.PlayerFleetUnitId, source.Id, source.IssuerFaction, source.Terms.Payment);

		engine.Commit(action);

		Assert.True(engine.World.ContractRegistry.IsCompleted(source.Id));
		Assert.Equal(beforeCredits + 50, engine.World.PlayerResources.GetBalance(ResourceId.Credits));
		var leadId = $"{source.Id}.lead-reward";
		Assert.True(engine.World.ContractRegistry.TryGet(leadId, out var lead));
		Assert.Equal(subtype, Assert.IsType<BlackMarketSaleObjective>(lead.Objective).MerchantSubtype);
		var state = GetLeadState(engine.World, leadId);
		Assert.Equal(EContractStatus.Active, state.Status);
		Assert.Equal(State.PlayerFleetUnitId, state.HolderUnitId);
		Assert.Equal(tick + LeadContractActivation.DefaultSaleDurationTicks, state.DeadlineTick);
		Assert.Contains(engine.World.Timeline.ToSnapshot().Pending, pair =>
			pair.Key == state.DeadlineTick + 1
			&& pair.Value.OfType<ExpireLeadSaleAction>().Any(expire => expire.ContractId == leadId));
	}

	[Fact]
	public void CompleteContract_SaveLoadPreservesRewardedLeadAndExpiry()
	{
		using var engine = CreateCompletableContract(EMerchantSubtype.Cores, out var source);
		engine.Commit(new CompleteContractAction(
			State.PlayerFleetUnitId, source.Id, source.IssuerFaction, source.Terms.Payment));
		var registry = PersistenceRegistry.CreateDefault();
		var captured = SaveDtoMapper.CaptureStarMap(engine.World, registry);
		var json = System.Text.Json.JsonSerializer.SerializeToElement(captured, registry.Options);
		var decoded = System.Text.Json.JsonSerializer.Deserialize<StarMapSaveDto>(json, registry.Options);
		var restored = SaveDtoMapper.RestoreStarMap(decoded!, registry);

		var leadId = $"{source.Id}.lead-reward";
		Assert.True(restored.ContractRegistry.IsCompleted(source.Id));
		Assert.True(restored.ContractRegistry.TryGet(leadId, out var lead));
		Assert.Equal(EMerchantSubtype.Cores, Assert.IsType<BlackMarketSaleObjective>(lead.Objective).MerchantSubtype);
		var state = GetLeadState(restored, leadId);
		Assert.Equal(EContractStatus.Active, state.Status);
		Assert.Contains(restored.Timeline.ToSnapshot().Pending, pair =>
			pair.Key == state.DeadlineTick + 1
			&& pair.Value.OfType<ExpireLeadSaleAction>().Any(expire => expire.ContractId == leadId));
	}

	[Fact]
	public void CompleteContract_SimulationUndoRemovesLeadAndExpiration()
	{
		using var engine = CreateCompletableContract(EMerchantSubtype.BlackMarket, out var source);
		var simulation = engine.CreateSimulation();
		var action = new CompleteContractAction(
			State.PlayerFleetUnitId, source.Id, source.IssuerFaction, source.Terms.Payment);
		var leadId = $"{source.Id}.lead-reward";
		var beforeCredits = simulation.World.PlayerResources.GetBalance(ResourceId.Credits);

		Assert.True(simulation.TryEnqueue(action));
		Assert.True(simulation.World.ContractRegistry.Contains(leadId));
		simulation.Dequeue();

		Assert.False(simulation.World.ContractRegistry.Contains(leadId));
		Assert.True(simulation.World.ContractRegistry.TryGetState(source.Id, out var restored));
		Assert.Equal(EContractStatus.Active, restored.Status);
		Assert.Equal(beforeCredits, simulation.World.PlayerResources.GetBalance(ResourceId.Credits));
		Assert.DoesNotContain(simulation.World.Timeline.ToSnapshot().Pending, pair =>
			pair.Value.OfType<ExpireLeadSaleAction>().Any(expire => expire.ContractId == leadId));
	}

	[Fact]
	public void CompleteContract_WhenFacilityContactsAreBusy_UsesSpaceMeeting()
	{
		using var engine = CreateCompletableContract(EMerchantSubtype.BlackMarket, out var source);
		foreach (var poi in engine.World.PointsOfInterest)
		{
			foreach (var facility in poi.Facilities)
			{
				foreach (var person in facility.Operators.Where(candidate =>
					candidate.Role == EFacilityOperatorRole.Dialog))
				{
					poi.OperatorTemporaryRoles.Grant(
						facility.Id, person.Name, EFacilityOperatorRole.StoryContact, "occupied");
				}
			}
		}

		engine.Commit(new CompleteContractAction(
			State.PlayerFleetUnitId, source.Id, source.IssuerFaction, source.Terms.Payment));

		Assert.True(engine.World.ContractRegistry.TryGet($"{source.Id}.lead-reward", out var lead));
		var sale = Assert.IsType<BlackMarketSaleObjective>(lead.Objective);
		Assert.IsType<BlackMarketSpaceMeetingDestination>(sale.Destination);
	}

	[Fact]
	public void AcceptSaveLoad_KeepsSalePresentationAndPurchases()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var runRegistry = new Inventory();
		var map = StarMap.Create(42, runRegistry);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		var contract = ContractFactory.Build(
			map,
			"lead-save-roundtrip",
			EContractKind.Lead,
			new LeadCreateArgs(
				ELeadKind.BlackMarketSale,
				new ContractNarrative("Quiet Opportunity", "A seller is available."),
				300,
				SpaceMeetingChance: 0,
				MerchantSubtype: EMerchantSubtype.Pilots));
		Assert.True(map.ContractRegistry.TryAdd(contract));
		var shipId = map.FleetRegistry.FleetOf(State.PlayerFleetUnitId).Members[0].Id;
		runRegistry.Register(
			ShipInstance.FromSpec(
				shipId,
				FighterSpec.Instance,
				ShipCatalog.FullFighterLoadout()),
			State.PlayerFleetUnitId);

		var runtimes = new ActorRuntimes<ActorRuntime>();
		runtimes.For(State.PlayerFleetUnitId);
		var engine = new Engine<StarMap, ActorRuntime>(map, runtimes);
		ContractActionTestContext.ActivateSale(engine.World, State.PlayerFleetUnitId, contract.Id);

		var captured = SaveDtoMapper.CaptureStarMap(engine.World, registry);
		var restored = SaveDtoMapper.RestoreStarMap(captured, registry, runRegistry);
		var lead = GetLeadState(restored, contract.Id);
		var sale = (BlackMarketSaleObjective)contract.Objective;
		var destination = (BlackMarketFacilityDestination)sale.Destination;

		Assert.True(restored.ContractRegistry.TryGet(contract.Id, out _));
		Assert.Equal(lead.DestinationOperatorName, lead.DestinationOperatorName);
		Assert.True(restored.GetPointOfInterest(destination.PoiId)
			.OperatorTemporaryRoles.TryGetAssignment(
				destination.FacilityId,
				lead.DestinationOperatorName!,
				out var assignment));
		Assert.Equal(EFacilityOperatorRole.Merchant, assignment.Role);
		Assert.Contains(contract.Id, assignment.SourceIds);
	}

	private static LeadContractState GetLeadState(StarMap map, string contractId)
	{
		Assert.True(map.ContractRegistry.TryGetState(contractId, out var state));
		return Assert.IsType<LeadContractState>(state);
	}

	private static Engine<StarMap, ActorRuntime> CreateCompletableContract(
		EMerchantSubtype subtype,
		out Contract source)
	{
		var map = new StarMapFixture().FreshWithBeatAHunt(42);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		var original = map.ContractRegistry.All.First(contract => contract.IsStoryObjective);
		source = original with
		{
			Id = "lead-reward-source",
			IsStoryObjective = false,
			Terms = new ContractTerms(ResourceBundle.Of(ResourceId.Credits, 50), subtype),
		};
		Assert.True(map.ContractRegistry.TryAdd(source));
		Assert.True(map.ContractRegistry.Activate(new HuntContractState(
			source.Id, EContractStatus.Active, 1, State.PlayerFleetUnitId, [], [])));
		var runtimes = new ActorRuntimes<ActorRuntime>();
		runtimes.For(State.PlayerFleetUnitId);
		return new Engine<StarMap, ActorRuntime>(map, runtimes);
	}
}
