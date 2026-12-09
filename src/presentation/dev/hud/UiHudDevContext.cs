using GrimSpace.Core.Ids;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Generation;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Generation;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Poi.Concrete;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Presentation.Scene;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.Presentation.Dev.Hud;

/// <summary>Generated run state for HUD dev preview scenes (F6).</summary>
public sealed class UiHudDevContext
{
	public const int DefaultSeed = 42;

	public State Run { get; }

	public StarSystemOrchestrator StarSystem => Run.StarSystem;

	public StarMap Map => StarSystem.Map;

	public UserIntentTranslator Intents { get; }

	private UiHudDevContext(State run)
	{
		Run = run;
		StarSystem.RefreshPlayerAgent();
		Intents = new UserIntentTranslator(
			State.PlayerFleetUnitId,
			StarSystem.ImmediatePlayerActions
			?? throw new InvalidOperationException("HUD previews require a player execution agent."));
	}

	public static UiHudDevContext Create(int seed = DefaultSeed)
	{
		var run = State.CreateNewRun(seed, tutorialsEnabled: false);
		run.StarSystem.TryGrantDebugResources(ResourceBundle.Create(
			(ResourceId.Credits, 50_000),
			(ResourceId.ScrapAlloy, 50_000),
			(ResourceId.IndustrialCore, 50_000),
			(ResourceId.Fuel, 50_000)));
		for (var index = 0; index < 4; index++)
			run.StarSystem.TryBumpDebugDangerProgression();
		PopulateContractBoard(run.StarSystem);
		return new UiHudDevContext(run);
	}

	public static UiHudDevContext CreateInventoryPreview()
	{
		var context = Create();
		var originalPilots = context.Run.PilotRegistry.All.Select(pilot => pilot.Id).ToArray();
		var setup = context.PreparePilotHirePreview();
		for (var slot = 0; slot < 4; slot++)
			if (!context.Intents.TryHirePilot(setup.Endpoint, slot))
				throw new InvalidOperationException($"Could not hire inventory preview pilot in slot {slot}.");
		foreach (var pilotId in originalPilots)
			if (!context.Run.TryDismissPilot(pilotId))
				throw new InvalidOperationException($"Could not remove starter preview pilot '{pilotId}'.");
		for (var bump = 0; bump < 4; bump++)
			context.Map.BumpDebugDangerProgression();
		foreach (var offer in CoreMerchantStock.Roll(context.Map, "inventory-preview-stash"))
			context.Run.ItemInventory.Register(offer.Item, State.PlayerFleetUnitId);
		context.StarSystem.RefreshPlayerAgent();
		return context;
	}

	public string PrepareCoreSalePreview() => PrepareMerchantSale(EMerchantSubtype.Cores);

	public readonly record struct ContractBoardVisit(
		string PoiId,
		string FacilityId,
		string OperatorName,
		int ContractCount);

	public bool TryFindContractBoardVisit(out ContractBoardVisit visit)
	{
		ContractBoardVisit? best = null;
		foreach (var poi in Map.PointsOfInterest)
		{
			foreach (var assignment in poi.OperatorTemporaryRoles.Assignments(EFacilityOperatorRole.Contracts))
			{
				var pending = assignment.SourceIds.Count(sourceId =>
					Map.ContractRegistry.TryGet(sourceId, out _)
					&& Map.ContractRegistry.IsPending(sourceId));
				if (pending == 0)
					continue;

				var candidate = new ContractBoardVisit(
					poi.Id,
					assignment.FacilityId,
					assignment.OperatorName,
					pending);
				if (best is null || candidate.ContractCount > best.Value.ContractCount)
					best = candidate;
			}
		}

		visit = best ?? default;
		return best is not null;
	}

	public string OperatorName(string poiId, string facilitySlug, string sceneSlotId)
	{
		var facilityId = Facility.ScopedId(poiId, facilitySlug);
		var facility = Map.GetPointOfInterest(poiId).GetFacility(facilityId);
		return facility.Operators.Single(operatorEntry =>
			operatorEntry.SceneSlotId == sceneSlotId).Name;
	}

	public FacilityMerchantEndpoint TradeHubEndpoint(
		string facilitySlug,
		string operatorSceneSlotId) =>
		new(
			SupplySystemPlan.Copper.TradeHubPoiId,
			Facility.ScopedId(SupplySystemPlan.Copper.TradeHubPoiId, facilitySlug),
			OperatorName(
				SupplySystemPlan.Copper.TradeHubPoiId,
				facilitySlug,
				operatorSceneSlotId));

	public MerchantCatalogQuote BuildCatalogQuote(
		MerchantEndpoint endpoint,
		EMerchantCatalog catalog,
		ShipInstance ship) =>
		new(endpoint, catalog, ship.Id, MerchantCatalog.ListFor(catalog, ship, Map));

	public readonly record struct PilotHirePreviewSetup(
		string ContractId,
		string PresentationTitle,
		LeadSaleMerchantEndpoint Endpoint);

	/// <summary>Accepted pilot lead in the same shape production uses before opening <see cref="PilotHiringHudOverlay"/>.</summary>
	public PilotHirePreviewSetup PreparePilotHirePreview()
	{
		var contractId = PrepareMerchantSale(EMerchantSubtype.Pilots);
		return new(
			contractId,
			PilotSalePresentationLabels.Title(Map, contractId),
			new LeadSaleMerchantEndpoint(contractId));
	}

	private string PrepareMerchantSale(EMerchantSubtype subtype)
	{
		// HUD dev context bumps danger for richer merchant tiers; pilot stock only exists at T0/T0.5.
		if (subtype == EMerchantSubtype.Pilots)
			Map.ResetDebugDangerProgression();

		var contractId = TypedIdGenerator.NextId($"dev-{subtype.ToString().ToLowerInvariant()}-sale");
		var args = new LeadCreateArgs(
			ELeadKind.BlackMarketSale,
			new ContractNarrative("Merchant sale preview", ""),
			LeadContractActivation.DefaultSaleDurationTicks,
			SpaceMeetingChance: 1.0,
			MerchantSubtype: subtype);
		if (!ContractFactory.TryBuildLead(Map, contractId, args, out var sale)
			|| !LeadContractActivation.TryBuildActiveState(
				Map, sale, State.PlayerFleetUnitId, Map.Timeline.Clock.Current, out var state))
			throw new InvalidOperationException($"Could not create {subtype} sale preview.");

		var runtime = new ActorRuntime();
		new GrantContractLeadRewardEffect(sale, state).Apply(Map, runtime, State.PlayerFleetUnitId);
		new ScheduleLeadSaleTimelineEffect(contractId, state.AcceptedAtTick!.Value, state.DeadlineTick)
			.Apply(Map, runtime, State.PlayerFleetUnitId);
		StarSystem.RefreshPlayerAgent();
		return contractId;
	}

	public Contract? SampleHuntContract() =>
		Map.ContractRegistry.Pending
			.FirstOrDefault(contract => contract.Objective is HuntObjective);

	private static void PopulateContractBoard(StarSystemOrchestrator orchestrator)
	{
		for (var wave = 0; wave < 12; wave++)
			orchestrator.AdvanceTicks(ContractBoardConfig.DefaultCadenceTicks);
	}
}
