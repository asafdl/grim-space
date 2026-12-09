using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Specs;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.Tests.World.StarSystem.Contracts;
using GrimSpace.Tests.World.StarSystem.Traffic;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class HirePilotActionTests
{
	[Theory]
	[InlineData(EMerchantSubtype.Pilots, 0)]
	[InlineData(EMerchantSubtype.BlackMarket, 0)]
	[InlineData(EMerchantSubtype.BlackMarket, 1)]
	public void Commit_MarksSlotPurchasedAndEmitsPilotHireCommitted(
		EMerchantSubtype subtype, double spaceMeetingChance)
	{
		var (engine, contract) = CreateAcceptedPilotsLeadEngine(
			"lead-hire-success", subtype, spaceMeetingChance);
		var map = engine.World;
		Assert.True(PilotRecruitment.TryGetHireCandidate(map, contract.Id, 1, out var candidate));
		SeedResources(map, PilotRecruitment.Price(map, candidate));
		var action = new HirePilotAction(
			State.PlayerFleetUnitId,
			new LeadSaleMerchantEndpoint(contract.Id),
			1);

		var history = engine.Commit(action);

		var lead = GetLeadState(map, contract.Id);
		Assert.Contains(1, lead.PurchasedPilotHireSlots);
		var committed = Assert.IsType<Record<PilotHireCommitted>>(
			Assert.Single(history, entry => entry is Record<PilotHireCommitted>));
		Assert.Equal(candidate.Profile.Name, committed.Value.Profile.Name);
		Assert.Equal(candidate.Profile.BackgroundId, committed.Value.Profile.BackgroundId);
		Assert.True(map.PilotRegistry!.TryGet(action.PilotId, out var pilot));
		Assert.Equal(action.ShipId, pilot.AssignedShipId);
		Assert.Equal(EType.RepurposedMiner, map.ItemInventory!.Get(action.ShipId).Spec.Chassis);
		Assert.Contains(map.FleetRegistry.FleetOf(action.ActorId).Members, member => member.Id == action.ShipId);
	}

	[Theory]
	[InlineData(0, EType.Fighter)]
	[InlineData(1, EType.RepurposedMiner)]
	[InlineData(2, EType.IndustrialGooper)]
	[InlineData(3, EType.Rogue)]
	public void Commit_CreatesClassMatchedBaselineShip(int slot, EType chassis)
	{
		var (engine, contract) = CreateAcceptedPilotsLeadEngine($"lead-hire-class-{slot}");
		var map = engine.World;
		Assert.True(PilotRecruitment.TryGetHireCandidate(map, contract.Id, slot, out var candidate));
		SeedResources(map, PilotRecruitment.Price(map, candidate));
		var action = new HirePilotAction(State.PlayerFleetUnitId, new LeadSaleMerchantEndpoint(contract.Id), slot);

		engine.Commit(action);

		var pilot = Assert.Single(map.PilotRegistry!.All);
		Assert.Equal(candidate.Profile.ClassId, pilot.ClassId);
		Assert.Equal(action.ShipId, pilot.AssignedShipId);
		var ship = map.ItemInventory!.Get(action.ShipId);
		Assert.Equal(chassis, ship.Spec.Chassis);
		Assert.Equal(EShipGearTier.T0, ShipLoadoutGearTier.FromLoadout(ship.Loadout, chassis));
	}

	[Fact]
	public void Simulation_Dequeue_UndoesDebitAndPurchasedSlot()
	{
		var (engine, contract) = CreateAcceptedPilotsLeadEngine("lead-hire-undo");
		var map = engine.World;
		Assert.True(PilotRecruitment.TryGetHireCandidate(map, contract.Id, 0, out var candidate));
		var price = PilotRecruitment.Price(map, candidate);
		SeedResources(map, price);
		var creditsBefore = map.PlayerResources.GetBalance(ResourceId.Credits);
		var action = new HirePilotAction(
			State.PlayerFleetUnitId,
			new LeadSaleMerchantEndpoint(contract.Id),
			0);
		var simulation = engine.CreateSimulation();
		var fleetBefore = simulation.World.FleetRegistry.FleetOf(action.ActorId);
		var identityBefore = simulation.World.PilotIdentity!.CaptureSnapshot();
		Assert.True(simulation.TryEnqueue(action));
		Assert.Contains(0, GetLeadState(simulation.World, contract.Id).PurchasedPilotHireSlots);
		Assert.True(simulation.World.PilotRegistry!.TryGet(action.PilotId, out var previewPilot));
		Assert.Equal(action.ShipId, previewPilot.AssignedShipId);
		Assert.True(simulation.World.ItemInventory!.TryGet(action.ShipId, out _));
		Assert.False(map.PilotRegistry!.TryGet(action.PilotId, out _));
		Assert.False(map.ItemInventory!.TryGet(action.ShipId, out _));
		simulation.Reevaluate();
		Assert.True(simulation.World.PilotRegistry!.TryGet(action.PilotId, out _));
		Assert.True(simulation.ReplayWorld(1).ItemInventory!.TryGet(action.ShipId, out _));
		price.TryGet(ResourceId.Credits, out var creditCost);
		Assert.Equal(creditsBefore - creditCost, simulation.World.PlayerResources.GetBalance(ResourceId.Credits));

		simulation.Dequeue();
		Assert.Empty(GetLeadState(simulation.World, contract.Id).PurchasedPilotHireSlots);
		Assert.Equal(creditsBefore, simulation.World.PlayerResources.GetBalance(ResourceId.Credits));
		Assert.False(simulation.World.PilotRegistry!.TryGet(action.PilotId, out _));
		Assert.False(simulation.World.ItemInventory!.TryGet(action.ShipId, out _));
		Assert.Equal(fleetBefore.Members, simulation.World.FleetRegistry.FleetOf(action.ActorId).Members);
		Assert.Equal(fleetBefore.Registrations, simulation.World.FleetRegistry.FleetOf(action.ActorId).Registrations);
		Assert.Equal(identityBefore.UsedNames, simulation.World.PilotIdentity!.CaptureSnapshot().UsedNames);
		Assert.Equal(identityBefore.UsedNicknames, simulation.World.PilotIdentity.CaptureSnapshot().UsedNicknames);

		engine.Commit(action);
		Assert.True(map.PilotRegistry.TryGet(action.PilotId, out var committedPilot));
		Assert.Equal(previewPilot.Name, committedPilot.Name);
		Assert.Equal(previewPilot.Nickname, committedPilot.Nickname);
		Assert.Equal(previewPilot.AssignedShipId, committedPilot.AssignedShipId);
	}

	[Fact]
	public void Commit_WithRun_UpdatesRosterInventoryAndFleet()
	{
		using var run = State.CreateNewRun(42);
		var map = run.StarSystem.Map;
		var contract = ContractFactory.Build(
			map,
			"lead-hire-run",
			EContractKind.Lead,
			new LeadCreateArgs(
				ELeadKind.BlackMarketSale,
				new ContractNarrative("Quiet Opportunity", "A seller is available."),
				300,
				SpaceMeetingChance: 0,
				MerchantSubtype: EMerchantSubtype.Pilots));
		Assert.True(map.ContractRegistry.TryAdd(contract));
		ContractActionTestContext.ActivateSale(map, State.PlayerFleetUnitId, contract.Id);
		run.StarSystem.RefreshPlayerAgent();
		SeedResources(map, PilotRecruitment.DefaultHirePrice(map));
		var action = new HirePilotAction(State.PlayerFleetUnitId, new LeadSaleMerchantEndpoint(contract.Id), 0);

		run.StarSystem.CommitSetup(action);

		Assert.True(run.PilotRegistry.TryGet(action.PilotId, out var pilot));
		Assert.Equal(action.ShipId, pilot.AssignedShipId);
		Assert.True(run.ItemInventory.IsOwnedBy(action.ShipId, action.ActorId));
		Assert.Contains(action.ShipId, run.GetFieldedShipIds());
		Assert.Contains(map.FleetRegistry.FleetOf(action.ActorId).Members, member => member.Id == action.ShipId);
	}

	[Fact]
	public void IsLegal_RejectsPurchasedSlot()
	{
		var (engine, contract) = CreateAcceptedPilotsLeadEngine("lead-hire-double");
		var map = engine.World;
		Assert.True(PilotRecruitment.TryGetHireCandidate(map, contract.Id, 0, out var candidate));
		SeedResources(map, PilotRecruitment.Price(map, candidate));
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var action = new HirePilotAction(State.PlayerFleetUnitId, endpoint, 0);
		var runtime = engine.ActorRuntimes.For(State.PlayerFleetUnitId);
		Assert.True(engine.CreateSimulation().TryEnqueue(action));
		engine.Commit(action);

		Assert.False(HirePilotActionDef.Instance.IsLegal(action, map, runtime));
	}

	[Theory]
	[InlineData(9, true)]
	[InlineData(10, false)]
	public void Commit_RespectsTenPilotRosterLimit(int pilotCount, bool canHire)
	{
		var (engine, contract) = CreateAcceptedPilotsLeadEngine("lead-hire-large-roster");
		var map = engine.World;
		map.PilotRegistry = new RunPilotRegistry();
		for (var index = 0; index < pilotCount; index++)
			map.PilotRegistry.Register(Pilot.CreateForShip($"existing-{index}"));
		Assert.True(PilotRecruitment.TryGetHireCandidate(map, contract.Id, 0, out var candidate));
		var price = PilotRecruitment.Price(map, candidate);
		SeedResources(map, price);
		var action = new HirePilotAction(
			State.PlayerFleetUnitId,
			new LeadSaleMerchantEndpoint(contract.Id),
			0);
		var creditsBefore = map.PlayerResources.GetBalance(ResourceId.Credits);

		Assert.Equal(canHire, engine.CreateSimulation().TryEnqueue(action));
		if (!canHire)
		{
			Assert.Empty(GetLeadState(map, contract.Id).PurchasedPilotHireSlots);
			Assert.Equal(creditsBefore, map.PlayerResources.GetBalance(ResourceId.Credits));
			return;
		}
		var history = engine.Commit(action);

		Assert.Contains(0, GetLeadState(map, contract.Id).PurchasedPilotHireSlots);
		Assert.Single(history, entry => entry is Record<PilotHireCommitted>);
		Assert.True(price.TryGet(ResourceId.Credits, out var creditCost));
		Assert.Equal(creditsBefore - creditCost, map.PlayerResources.GetBalance(ResourceId.Credits));
	}

	[Fact]
	public void Simulation_TwoHiresAtNinePilotsRejectsSecondAndPreservesLiveWorld()
	{
		var (engine, contract) = CreateAcceptedPilotsLeadEngine("lead-hire-last-slot");
		var map = engine.World;
		for (var index = 0; index < 9; index++)
			map.PilotRegistry!.Register(Pilot.CreateForShip($"existing-{index}"));
		SeedResources(map, PilotRecruitment.DefaultHirePrice(map));
		var endpoint = new LeadSaleMerchantEndpoint(contract.Id);
		var first = new HirePilotAction(State.PlayerFleetUnitId, endpoint, 0);
		var second = new HirePilotAction(State.PlayerFleetUnitId, endpoint, 1);
		var simulation = engine.CreateSimulation();

		Assert.True(simulation.TryEnqueue(first));
		Assert.False(simulation.TryEnqueue(second));
		Assert.Equal(10, simulation.World.PilotRegistry!.All.Count);
		Assert.Equal(9, map.PilotRegistry!.All.Count);
		engine.Commit(first, second);
		Assert.Equal(10, map.PilotRegistry.All.Count);
		Assert.True(map.PilotRegistry.TryGet(first.PilotId, out _));
		Assert.False(map.PilotRegistry.TryGet(second.PilotId, out _));
		Assert.DoesNotContain(1, GetLeadState(map, contract.Id).PurchasedPilotHireSlots);
	}

	[Fact]
	public void RecruitmentActionIds_SurvivePersistence()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var hire = new HirePilotAction(State.PlayerFleetUnitId, new LeadSaleMerchantEndpoint("lead"), 0);
		var accept = new AcceptDistressRecruitAction(State.PlayerFleetUnitId, "pending");

		var restoredHire = Assert.IsType<HirePilotAction>(registry.Read(registry.Write(hire)));
		var restoredAccept = Assert.IsType<AcceptDistressRecruitAction>(registry.Read(registry.Write(accept)));

		Assert.Equal((hire.PilotId, hire.ShipId), (restoredHire.PilotId, restoredHire.ShipId));
		Assert.Equal((accept.PilotId, accept.ShipId), (restoredAccept.PilotId, restoredAccept.ShipId));
	}

	[Fact]
	public void IsLegal_RejectsMissingRunStateAndIdCollisions()
	{
		var (engine, contract) = CreateAcceptedPilotsLeadEngine("lead-hire-invalid-state");
		var map = engine.World;
		SeedResources(map, PilotRecruitment.DefaultHirePrice(map));
		var action = new HirePilotAction(State.PlayerFleetUnitId, new LeadSaleMerchantEndpoint(contract.Id), 0);
		var runtime = engine.ActorRuntimes.For(action.ActorId);
		var roster = map.PilotRegistry!;
		var identity = map.PilotIdentity!;

		map.PilotRegistry = null;
		Assert.False(HirePilotActionDef.Instance.IsLegal(action, map, runtime));
		map.PilotRegistry = roster;
		map.PilotIdentity = null;
		Assert.False(HirePilotActionDef.Instance.IsLegal(action, map, runtime));
		map.PilotIdentity = identity;

		var existing = Pilot.CreateForShip("existing");
		roster.Register(existing);
		Assert.False(HirePilotActionDef.Instance.IsLegal(action with { PilotId = existing.Id }, map, runtime));
		var existingShip = map.ItemInventory!.ShipsOwnedBy(action.ActorId).First();
		Assert.False(HirePilotActionDef.Instance.IsLegal(action with { ShipId = existingShip.Id }, map, runtime));
	}

	private static (Engine<StarMap, ActorRuntime> Engine, Contract Contract) CreateAcceptedPilotsLeadEngine(
		string contractId,
		EMerchantSubtype subtype = EMerchantSubtype.Pilots,
		double spaceMeetingChance = 0)
	{
		var registry = new Inventory();
		var map = StarMap.Create(42, registry);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		var contract = ContractFactory.Build(
			map,
			contractId,
			EContractKind.Lead,
			new LeadCreateArgs(
				ELeadKind.BlackMarketSale,
				new ContractNarrative("Quiet Opportunity", "A seller is available."),
				300,
				SpaceMeetingChance: spaceMeetingChance,
				MerchantSubtype: subtype));
		Assert.True(map.ContractRegistry.TryAdd(contract));
		var shipId = map.FleetRegistry.FleetOf(State.PlayerFleetUnitId).Members[0].Id;
		registry.Register(
			ShipInstance.FromSpec(shipId, FighterSpec.Instance, ShipCatalog.FullFighterLoadout()),
			State.PlayerFleetUnitId);
		map = map.Fork();
		map.PilotRegistry = new RunPilotRegistry();
		map.PilotIdentity = new PilotIdentityAllocator();

		var runtimes = new ActorRuntimes<ActorRuntime>();
		runtimes.For(State.PlayerFleetUnitId);
		var engine = new Engine<StarMap, ActorRuntime>(map, runtimes);
		ContractActionTestContext.ActivateSale(engine.World, State.PlayerFleetUnitId, contract.Id);
		return (engine, contract);
	}

	private static LeadContractState GetLeadState(StarMap map, string contractId)
	{
		Assert.True(map.ContractRegistry.TryGetState(contractId, out var state));
		return Assert.IsType<LeadContractState>(state);
	}

	private static void SeedResources(StarMap map, ResourceBundle bundle)
	{
		var runtime = new ActorRuntime();
		var doubled = new Dictionary<ResourceId, int>();
		foreach (var (id, amount) in bundle)
			doubled[id] = amount * 2;
		new ChangeResourceEffect(TransactionSource.MerchantPurchase, ResourceBundle.Create(doubled))
			.Apply(map, runtime, "seed");
	}
}
