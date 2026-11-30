using Godot;
using GrimSpace.Core.Actions;
using GrimSpace.Run.Items;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Agents;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Presentation.Camera;
using GrimSpace.World.StarSystem.Presentation.Diagnostics;
using GrimSpace.World.StarSystem.Presentation.Picking;

namespace GrimSpace.World.StarSystem.Presentation.Scene;

public sealed class UserIntentTranslator
{
	private readonly StarMapPlayerExecutionAgent? _playerAgent;
	private readonly Func<Coord, Coord>? _resolveDestination;
	private readonly Func<MapInteractiveTarget>? _resolveTarget;
	private readonly Func<MapInteractiveTarget>? _resolveClickTarget;
	private readonly string? _actorId;
	private readonly IImmediateActionSink? _immediateActions;
	private Vector2? _lmbPressPosition;
	private MapInteractiveTarget? _lmbPressUnit;

	public UserIntentTranslator(
		StarMapPlayerExecutionAgent playerAgent,
		Func<Coord, Coord>? resolveDestination,
		Func<MapInteractiveTarget> resolveTarget,
		Func<MapInteractiveTarget>? resolveClickTarget = null)
	{
		_playerAgent = playerAgent;
		_resolveDestination = resolveDestination;
		_resolveTarget = resolveTarget;
		_resolveClickTarget = resolveClickTarget;
	}

	public UserIntentTranslator(string actorId, IImmediateActionSink immediateActions)
	{
		ArgumentException.ThrowIfNullOrEmpty(actorId);
		ArgumentNullException.ThrowIfNull(immediateActions);
		_actorId = actorId;
		_immediateActions = immediateActions;
	}

	public bool TryAcceptContract(string contractId)
	{
		return TrySubmitImmediately(new AcceptContractAction(
			FacilityActorId(),
			contractId));
	}

	public bool TryDeclineContract(string contractId) =>
		TrySubmitImmediately(new DeclineContractAction(
			FacilityActorId(),
			contractId));

	public bool TryPurchase(
		string poiId,
		string facilityId,
		string operatorName,
		EMerchantCatalog catalog,
		MerchantCatalog.Offering offering,
		MerchantCatalog.Target target,
		ShipInstance before,
		ResourceBundle quotedCost) =>
		TryPurchase(
			new FacilityMerchantEndpoint(poiId, facilityId, operatorName),
			catalog,
			offering,
			target,
			before,
			quotedCost);

	public bool TryPurchase(
		MerchantEndpoint endpoint,
		EMerchantCatalog catalog,
		MerchantCatalog.Offering offering,
		MerchantCatalog.Target target,
		ShipInstance before,
		ResourceBundle quotedCost) =>
		TrySubmitImmediately(new PurchaseAction(
			FacilityActorId(),
			endpoint,
			catalog,
			offering,
			target,
			before,
			quotedCost));

	public bool TryFetchMerchantCatalog(
		MerchantEndpoint endpoint,
		EMerchantCatalog catalog,
		ShipInstance shipSnapshot) =>
		TrySubmitImmediately(new FetchMerchantCatalogAction(
			FacilityActorId(),
			endpoint,
			catalog,
			shipSnapshot));

	public bool TryHirePilot(LeadSaleMerchantEndpoint endpoint, int slot) =>
		TrySubmitImmediately(new HirePilotAction(FacilityActorId(), endpoint, slot));

	public bool TryPurchaseCore(LeadSaleMerchantEndpoint endpoint, int slot, string coreId) =>
		TrySubmitImmediately(new PurchaseCoreAction(FacilityActorId(), endpoint, slot, coreId));

	public bool TryInstallCore(string coreId, string shipId, CoreSlot slot, string? expectedCoreId) =>
		TrySubmitImmediately(new InstallCoreAction(FacilityActorId(), coreId, shipId, slot, expectedCoreId));

	public bool TryScrapCores(IReadOnlyList<string> coreIds, string? battleId = null) =>
		TrySubmitImmediately(new ScrapCoresAction(FacilityActorId(), coreIds, battleId));

	public bool TryCompleteDeliveryFacilityLeg(
		string poiId,
		string facilityId,
		string operatorName,
		string contractId,
		int legIndex,
		string? meetingId) =>
		TrySubmitImmediately(new CompleteDeliveryFacilityLegAction(
			FacilityActorId(),
			poiId,
			facilityId,
			operatorName,
			contractId,
			legIndex,
			meetingId));

	public bool TryHandleMouseButton(InputEventMouseButton mouseButton, out bool unreachable)
	{
		var resolveTarget = _resolveTarget
			?? throw new InvalidOperationException("Map intents require a target resolver.");
		unreachable = false;
		if (mouseButton.ButtonIndex == MouseButton.Left && mouseButton.Pressed)
		{
			_lmbPressPosition = mouseButton.Position;
			var pressTarget = resolveTarget();
			_lmbPressUnit = pressTarget.Kind == MapInteractiveTargetKind.Unit ? pressTarget : null;
			return true;
		}

		if (mouseButton.ButtonIndex != MouseButton.Left
			|| mouseButton.Pressed
			|| _lmbPressPosition is not { } pressPosition
			|| pressPosition.DistanceTo(mouseButton.Position) >= 4f)
		{
			_lmbPressPosition = null;
			_lmbPressUnit = null;
			return false;
		}

		_lmbPressPosition = null;
		var target = _lmbPressUnit
			?? (_resolveClickTarget ?? resolveTarget)();
		_lmbPressUnit = null;
		var result = TryQueueIntent(target);
		unreachable = result is CourseCommandResult.Unreachable;
		return result is not CourseCommandResult.Ignored;
	}

	public CourseCommandResult TryQueueIntent(MapInteractiveTarget target)
	{
		return target.Kind switch
		{
			MapInteractiveTargetKind.Unit when target.Unit is { } unit =>
				PlayerAgent().TryQueuePursueFleet(unit.UnitId),
			MapInteractiveTargetKind.Wreck when target.WreckContractId is { } wreckContractId =>
				PlayerAgent().TryQueueWreckContact(wreckContractId),
			MapInteractiveTargetKind.SelfClickNoOp =>
				new CourseCommandResult.SelfClickIgnored(),
			MapInteractiveTargetKind.None
				or MapInteractiveTargetKind.Landmark
				or MapInteractiveTargetKind.Dock
				or MapInteractiveTargetKind.Poi when target.MoveGridPoint is { } pick =>
				PlayerAgent().TryQueueMove(_resolveDestination?.Invoke(pick) ?? pick),
			_ => LogMovePickMissAndIgnore(),
		};
	}

	private StarMapPlayerExecutionAgent PlayerAgent() =>
		_playerAgent
		?? throw new InvalidOperationException("Map intents require a player execution agent.");

	private string FacilityActorId() =>
		_actorId
		?? throw new InvalidOperationException("Facility intents require a player actor.");

	private bool TrySubmitImmediately(IAction action)
	{
		var actions = _immediateActions
			?? throw new InvalidOperationException(
				"Facility intents require an immediate action sink.");
		return actions.TryEnqueue([action]) && actions.CommitImmediately();
	}

	private CourseCommandResult LogMovePickMissAndIgnore()
	{
		StarMapPresentationDiagnostics.LogMovePickMiss();
		return new CourseCommandResult.Ignored();
	}
}
