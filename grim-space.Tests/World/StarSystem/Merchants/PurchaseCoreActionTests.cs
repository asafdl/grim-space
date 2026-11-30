using System.Text.Json;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.Tests.World.StarSystem.Contracts;
using GrimSpace.Tests.World.StarSystem.Traffic;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class PurchaseCoreActionTests
{
	[Theory]
	[InlineData(1, 75, 100, 0)]
	[InlineData(2, 125, 120, 0)]
	[InlineData(3, 250, 380, 1)]
	[InlineData(4, 500, 500, 5)]
	public void Commit_ChargesAllTierResourcesAndTransfersExactCore(
		int tier, int credits, int alloy, int industrialCores)
	{
		var (engine, contract) = CreateSale(tier: tier);
		var map = engine.World;
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var offer = CoreMerchantStock.AvailableFor(map, endpoint)[0];
		var funds = ResourceBundle.Create(
			(ResourceId.Credits, credits), (ResourceId.ScrapAlloy, alloy),
			(ResourceId.IndustrialCore, industrialCores));
		SeedResources(map, funds);
		var action = new PurchaseCoreAction(State.PlayerFleetUnitId, endpoint, offer.Slot, offer.Item.Id);

		var history = engine.Commit(action);

		var fact = Assert.IsType<Record<CorePurchaseCommitted>>(
			Assert.Single(history, entry => entry is Record<CorePurchaseCommitted>)).Value;
		Assert.Equal(funds, fact.Cost);
		Assert.True(offer.Item.Matches(fact.Item));
		var purchased = Assert.IsType<CoreItem>(map.ItemInventory!.GetItem(offer.Item.Id));
		Assert.True(offer.Item.Matches(purchased));
		Assert.True(map.ItemInventory.IsPlayerOwned(purchased.Id));
		Assert.All(Enum.GetValues<ResourceId>(), resource =>
			Assert.Equal(0, map.PlayerResources.GetBalance(resource)));
		Assert.DoesNotContain(CoreMerchantStock.AvailableFor(map, endpoint), row => row.Slot == offer.Slot);
		Assert.False(engine.CreateSimulation().TryEnqueue(action));
	}

	[Theory]
	[InlineData(ResourceId.Credits)]
	[InlineData(ResourceId.ScrapAlloy)]
	[InlineData(ResourceId.IndustrialCore)]
	public void MissingAnyRequiredCurrency_RejectsWithoutChangingStockOrInventory(ResourceId missing)
	{
		var (engine, contract) = CreateSale(tier: 4);
		var map = engine.World;
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var offer = CoreMerchantStock.AvailableFor(map, endpoint)[0];
		var funds = ResourceBundle.Create(offer.Cost.ToDictionary(
			entry => entry.Key, entry => entry.Value - (entry.Key == missing ? 1 : 0)));
		SeedResources(map, funds);

		Assert.False(engine.CreateSimulation().TryEnqueue(
			new PurchaseCoreAction(State.PlayerFleetUnitId, endpoint, 0, offer.Item.Id)));
		Assert.Equal(8, CoreMerchantStock.AvailableFor(map, endpoint).Count);
		Assert.False(map.ItemInventory!.TryGetItem(offer.Item.Id, out _));
		Assert.All(funds, entry => Assert.Equal(entry.Value, map.PlayerResources.GetBalance(entry.Key)));
	}

	[Fact]
	public void Commit_WithRun_UpdatesSharedInventoryAndPreservesPilotRoster()
	{
		using var run = State.CreateNewRun(42);
		var map = run.StarSystem.Map;
		var contract = CoreMerchantStockTests.BuildLead(map, "core-sale-run");
		Assert.True(map.ContractRegistry.TryAdd(contract));
		run.StarSystem.CommitSetup(ContractActionTestContext.Accept(map, State.PlayerFleetUnitId, contract.Id));
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var offer = CoreMerchantStock.AvailableFor(map, endpoint)[0];
		SeedResources(map, offer.Cost);
		var pilotsBefore = run.PilotRegistry.All.Select(pilot => pilot.Id).ToArray();

		run.StarSystem.CommitSetup(new PurchaseCoreAction(
			State.PlayerFleetUnitId, endpoint, offer.Slot, offer.Item.Id));

		Assert.True(offer.Item.Matches(Assert.IsType<CoreItem>(run.ItemInventory.GetItem(offer.Item.Id))));
		Assert.True(run.ItemInventory.IsPlayerOwned(offer.Item.Id));
		Assert.Equal(pilotsBefore, run.PilotRegistry.All.Select(pilot => pilot.Id));
		Assert.Equal(7, CoreMerchantStock.AvailableFor(map, endpoint).Count);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void Simulation_UndoRestoresStockAndResourcesWithoutChangingLiveRun(double meetingChance)
	{
		var (engine, contract) = CreateSale(meetingChance: meetingChance);
		var map = engine.World;
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var offer = CoreMerchantStock.AvailableFor(map, endpoint)[0];
		SeedResources(map, offer.Cost);
		var action = new PurchaseCoreAction(State.PlayerFleetUnitId, endpoint, 0, offer.Item.Id);
		var simulation = engine.CreateSimulation();

		Assert.True(simulation.TryEnqueue(action));
		Assert.Equal(7, CoreMerchantStock.AvailableFor(simulation.World, endpoint).Count);
		Assert.True(simulation.World.ItemInventory!.IsPlayerOwned(offer.Item.Id));
		Assert.Equal(8, CoreMerchantStock.AvailableFor(map, endpoint).Count);
		Assert.False(map.ItemInventory!.TryGetItem(offer.Item.Id, out _));
		simulation.Reevaluate();
		Assert.True(simulation.World.ItemInventory!.IsPlayerOwned(offer.Item.Id));
		Assert.True(simulation.ReplayWorld(1).ItemInventory!.IsPlayerOwned(offer.Item.Id));
		simulation.Dequeue();

		Assert.Equal(8, CoreMerchantStock.AvailableFor(simulation.World, endpoint).Count);
		Assert.False(simulation.World.ItemInventory!.TryGetItem(offer.Item.Id, out _));
		Assert.All(offer.Cost, entry =>
			Assert.Equal(entry.Value, simulation.World.PlayerResources.GetBalance(entry.Key)));
		engine.Commit(action);
		Assert.True(map.ItemInventory.IsPlayerOwned(offer.Item.Id));
	}

	[Fact]
	public void Purchase_RejectsWrongEndpointIdentityActorAndExpiredSale()
	{
		var (engine, contract) = CreateSale();
		var map = engine.World;
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var offer = CoreMerchantStock.AvailableFor(map, endpoint)[0];
		SeedResources(map, offer.Cost);
		var action = new PurchaseCoreAction(State.PlayerFleetUnitId, endpoint, 0, offer.Item.Id);
		Assert.False(engine.CreateSimulation().TryEnqueue(action with { ExpectedCoreId = "stale-core" }));
		Assert.False(engine.CreateSimulation().TryEnqueue(action with { Slot = -1 }));
		Assert.False(engine.CreateSimulation().TryEnqueue(action with { ActorId = "other-fleet" }));

		var lead = GetLead(map, contract.Id);
		map.ContractRegistry.ReplaceState(lead with { HolderUnitId = "other-fleet" });
		Assert.False(engine.CreateSimulation().TryEnqueue(action));
		map.ContractRegistry.ReplaceState(lead);
		Assert.False(MerchantPurchaseValidation.EndpointServesMerchantSubtype(
			map, endpoint, EMerchantSubtype.Pilots));
		var pilotContract = ContractFactory.Build(map, "pilot-sale", EContractKind.Lead,
			new LeadCreateArgs(ELeadKind.BlackMarketSale, new ContractNarrative("Pilot sale", "Pilots."),
				300, SpaceMeetingChance: 1, MerchantSubtype: EMerchantSubtype.BlackMarket));
		Assert.True(map.ContractRegistry.TryAdd(pilotContract));
		engine.Commit(ContractActionTestContext.Accept(map, State.PlayerFleetUnitId, pilotContract.Id));
		Assert.False(engine.CreateSimulation().TryEnqueue(
			action with { Endpoint = new LeadSaleMerchantEndpoint(pilotContract.Id) }));

		map.Timeline.Clock.Set(lead.DeadlineTick + 1);
		Assert.Empty(CoreMerchantStock.AvailableFor(map, endpoint));
		Assert.False(engine.CreateSimulation().TryEnqueue(action));
	}

	[Fact]
	public void SaveLoad_PreservesSoldSlotsExactStockPricesAndPurchasedCore()
	{
		var (engine, contract) = CreateSale();
		var map = engine.World;
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var offer = CoreMerchantStock.AvailableFor(map, endpoint)[0];
		SeedResources(map, offer.Cost);
		var action = new PurchaseCoreAction(State.PlayerFleetUnitId, endpoint, 0, offer.Item.Id);
		engine.Commit(action);
		var registry = PersistenceRegistry.CreateDefault();
		var inventory = new Inventory();
		foreach (var item in map.ItemInventory!.RootItems)
		{
			Assert.True(map.ItemInventory.TryGetOwnerId(item.Id, out var owner));
			var dto = SaveDtoMapper.CaptureInventoryItem(item, owner);
			inventory.Register(SaveDtoMapper.RestoreInventoryItem(dto), owner);
		}
		var json = JsonSerializer.Serialize(SaveDtoMapper.CaptureStarMap(map, registry), registry.Options);
		var dtoMap = JsonSerializer.Deserialize<StarMapSaveDto>(json, registry.Options)!;
		var restored = SaveDtoMapper.RestoreStarMap(dtoMap, registry, inventory);

		Assert.Equal([0], GetLead(restored, contract.Id).PurchasedCoreSlots);
		Assert.True(offer.Item.Matches(Assert.IsType<CoreItem>(inventory.GetItem(offer.Item.Id))));
		var remaining = CoreMerchantStock.AvailableFor(map, endpoint);
		var loaded = CoreMerchantStock.AvailableFor(restored, endpoint);
		Assert.Equal(remaining.Count, loaded.Count);
		for (var index = 0; index < remaining.Count; index++)
		{
			Assert.True(remaining[index].Item.Matches(loaded[index].Item));
			Assert.Equal(remaining[index].Cost, loaded[index].Cost);
		}
		Assert.IsType<PurchaseCoreAction>(registry.Read(registry.Write(action)));
		var record = Assert.Single(restored.Timeline.ToSnapshot().History
			.SelectMany(entry => entry.Value).OfType<Record<CorePurchaseCommitted>>());
		Assert.True(offer.Item.Matches(record.Value.Item));
		Assert.Equal(offer.Cost, record.Value.Cost);
	}

	private static (Engine<StarMap, ActorRuntime> Engine, Contract Contract) CreateSale(
		int? tier = null, double meetingChance = 0)
	{
		var inventory = new Inventory();
		var map = StarMap.Create(42, inventory);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		var contract = CoreMerchantStockTests.BuildLead(map, "core-sale", meetingChance);
		if (tier is { } fixedTier)
		{
			var sale = (BlackMarketSaleObjective)contract.Objective;
			var stock = sale.CoreOfferings.Select(offer => offer.Slot != 0 ? offer :
				offer with
				{
					Item = new CoreItem(offer.Item.Id, ECoreKind.Shield, fixedTier,
						CoreModifierCatalog.RollableModifiersFor(ECoreKind.Shield).Take(fixedTier)
							.Select(modifier => new CoreModifier(modifier.Kind,
								CoreModifierCatalog.ValueBandFor(modifier.Kind).Minimum)).ToArray()),
					Cost = CoreMerchantStock.PriceFor(fixedTier),
				}).ToArray();
			contract = contract with
			{
				Objective = new BlackMarketSaleObjective(sale.Destination, sale.MerchantSubtype,
					sale.DurationTicks, stock),
			};
		}
		Assert.True(map.ContractRegistry.TryAdd(contract));
		var runtimes = new ActorRuntimes<ActorRuntime>();
		var engine = new Engine<StarMap, ActorRuntime>(map, runtimes);
		engine.Commit(ContractActionTestContext.Accept(map, State.PlayerFleetUnitId, contract.Id));
		return (engine, contract);
	}

	private static LeadContractState GetLead(StarMap map, string contractId)
	{
		Assert.True(map.ContractRegistry.TryGetState(contractId, out var state));
		return Assert.IsType<LeadContractState>(state);
	}

	private static void SeedResources(StarMap map, ResourceBundle funds)
	{
		var change = Enum.GetValues<ResourceId>().ToDictionary(id => id, id =>
		{
			funds.TryGet(id, out var amount);
			return amount - map.PlayerResources.GetBalance(id);
		});
		Assert.True(map.PlayerResources.TryApply(ResourceBundle.Create(change)));
	}
}
