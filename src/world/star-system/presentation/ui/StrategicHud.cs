using Godot;
using GrimSpace.Application;
using GrimSpace.Components;
using GrimSpace.Core.Actions;
using GrimSpace.Pilots;
using GrimSpace.Presentation.Support;
using GrimSpace.Run;
using GrimSpace.Ui.Components;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Presentation.Scene;
using GrimSpace.World.StarSystem.Objectives;
using GrimSpace.World.StarSystem.Resources;
using FleetTravel = GrimSpace.World.StarSystem.Units.FleetTravel;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

/// <summary>Binds resource feed and objectives sync for <c>strategic_hud.tscn</c>.</summary>
public partial class StrategicHud : CanvasLayer
{
	/// <summary>Above map UI (layer 11) facade pins; below pause menu (layer 15).</summary>
	private const int ModalCanvasLayer = 14;
	private const int PilotSpeechCanvasLayer = 12;
	private const float HintGap = 16f;

	private static State? _landmarkHintPresentedFor;
	private static State? _fleetInventoryHintRun;
	private static int _fleetInventoryHintStashCount;
	private static State? _fleetInventoryHintPresentedFor;

	private PilotSpeechHost _pilotSpeech = null!;
	private CanvasLayer _modalLayer = null!;
	private ObjectivesHud _objectivesHud = null!;
	private ResourceHud _resourceHud = null!;
	private ResourceTransactionFeed _resourceFeed = null!;
	private IDisposable _contractStateSubscription = null!;
	private PlayerFleetHud _playerFleetHud = null!;
	private FleetInventoryHudOverlay _pilotSheet = null!;
	private SystemErrorBanner _errorBanner = null!;
	private ReportIssueDialog _reportIssueDialog = null!;
	private StarSystemOrchestrator _orchestrator = null!;
	private bool _landmarkHintOpen;
	private bool _fleetInventoryHintOpen;

	public ObjectivesHud Objectives => _objectivesHud;
	public PlayerFleetHud PlayerFleet => _playerFleetHud;
	public bool IsBlockingModalOpen => _pilotSheet.IsOpen;
	public void PresentInsufficientFunds() => _resourceHud.PresentInsufficientFunds();

	internal PilotSpeechHost CreateOpeningSpeech(string dealerId, Func<PilotSpeechHost.Anchor?> dealerAnchor) =>
		new(id => id == dealerId
			? dealerAnchor()
			: PilotSpeechHost.PortraitAnchor(_playerFleetHud.PortraitAnchorFor(id)), PilotSpeechCanvasLayer)
		{
			Timing = PilotSpeechTiming.Cutscene,
		};
	public void PresentSystemError(string summary, string technicalDetails)
	{
		GD.PushError(technicalDetails);
		_errorBanner.ShowError(summary, technicalDetails);
	}

	public override void _Ready()
	{
		_objectivesHud = GetNode<ObjectivesHud>("ObjectivesHud");
		if (Session.Instance.Run.TutorialState?.DealerPaymentPending == true)
			_objectivesHud.Hide();
		_resourceHud = GetNode<ResourceHud>("ResourceHud");
		_playerFleetHud = GetNode<PlayerFleetHud>("PlayerFleetHud");
		_modalLayer = new CanvasLayer { Layer = ModalCanvasLayer };
		AddChild(_modalLayer);
		_pilotSheet = new FleetInventoryHudOverlay();
		_modalLayer.AddChild(_pilotSheet);
		_errorBanner = new SystemErrorBanner();
		_errorBanner.ReportRequested += OnErrorReportRequested;
		_modalLayer.AddChild(_errorBanner);
		_reportIssueDialog = new ReportIssueDialog();
		_modalLayer.AddChild(_reportIssueDialog);
		_orchestrator = Session.Instance.Run.StarSystem;
		var inventoryCommands = new CoreInventoryCommands(Session.Instance.Run,
			new UserIntentTranslator(State.PlayerFleetUnitId,
				_orchestrator.ImmediatePlayerActions
				?? throw new InvalidOperationException("Inventory requires immediate player actions.")),
			OnWorldUpdated, PresentSystemError);
		_pilotSheet.InstallRequested += inventoryCommands.TryInstall;
		_pilotSheet.ScrapRequested += inventoryCommands.TryScrap;
		_orchestrator.WorldUpdated += OnWorldUpdated;
		_resourceFeed = new ResourceTransactionFeed();
		_resourceFeed.Bind(Session.Instance.Run.Transitions, _orchestrator, _resourceHud);
		_contractStateSubscription =
			_orchestrator.Subscribe<Record<ContractStateChanged>>(OnContractStateChanged);
		_objectivesHud.DismissRequested += OnObjectiveDismissRequested;
		_playerFleetHud.FleetInventoryRequested += OnFleetInventoryRequested;
		_playerFleetHud.PilotSheetRequested += OnPilotSheetRequested;
		_pilotSheet.SkillLearnRequested += OnPilotSkillLearnRequested;
		_pilotSheet.DismissRequested += OnPilotDismissRequested;
		_pilotSheet.IdentityEdited += OnPilotIdentityEdited;
		_pilotSheet.PaletteRandomizeRequested += OnPilotPaletteRandomizeRequested;
		SetProcess(true);
		SyncObjectives();
		Session.Instance.Run.RefreshPilotAssignments();
		_pilotSpeech = new PilotSpeechHost(_playerFleetHud.PortraitAnchorFor, PilotSpeechCanvasLayer);
		AddChild(_pilotSpeech);
		_playerFleetHud.BindBarks(Session.Instance.Run.Barks, _pilotSpeech);
		_playerFleetHud.Sync(Session.Instance.Run);
	}

	public override void _Process(double delta)
	{
		SyncObjectives();
		if (_objectivesHud.Visible)
			PresentFleetInventoryHint();
		SyncTravelFuelStatus();
		_playerFleetHud.Sync(Session.Instance.Run);
	}

	public override void _ExitTree()
	{
		_objectivesHud.DismissRequested -= OnObjectiveDismissRequested;
		_playerFleetHud.FleetInventoryRequested -= OnFleetInventoryRequested;
		_playerFleetHud.PilotSheetRequested -= OnPilotSheetRequested;
		_pilotSheet.SkillLearnRequested -= OnPilotSkillLearnRequested;
		_pilotSheet.DismissRequested -= OnPilotDismissRequested;
		_pilotSheet.IdentityEdited -= OnPilotIdentityEdited;
		_pilotSheet.PaletteRandomizeRequested -= OnPilotPaletteRandomizeRequested;
		_errorBanner.ReportRequested -= OnErrorReportRequested;
		_contractStateSubscription.Dispose();
		_resourceFeed.Dispose();
		_orchestrator.WorldUpdated -= OnWorldUpdated;
		if (_landmarkHintOpen || _fleetInventoryHintOpen)
			Session.Instance.HintDialogHost.CloseHint();
	}

	private void OnWorldUpdated()
	{
		if (_pilotSheet.IsOpen)
			_pilotSheet.Sync(Session.Instance.Run);
	}

	private void OnContractStateChanged(Record<ContractStateChanged> record)
	{
		var change = record.Value;
		if (!string.Equals(change.HolderUnitId, State.PlayerFleetUnitId, StringComparison.Ordinal))
			return;

		if (change.Status == EContractStatus.Active)
			SyncObjectives();
		_objectivesHud.NotifyContractStateChanged(change.ContractId, change.Status);
		if (change.Status != EContractStatus.Active)
			SyncObjectives();
	}

	private void OnObjectiveDismissRequested(string contractId)
	{
		if (_orchestrator.TryCommitPlayerInput(new DismissContractAction(
			State.PlayerFleetUnitId,
			contractId)))
			return;

		GD.PushWarning($"Unable to dismiss contract '{contractId}'.");
	}

	public bool TryHandleInput(InputEvent @event)
	{
		if (@event.IsActionPressed("map_fleet_management", false, true))
		{
			if (_pilotSheet.IsOpen)
				return false;

			OnFleetInventoryRequested();
			return true;
		}

		return _pilotSheet.TryHandleInput(@event);
	}

	private void OnFleetInventoryRequested()
	{
		var run = Session.Instance.Run;
		var pilot = run.PilotRegistry.All.FirstOrDefault();
		if (pilot is null)
		{
			GD.PushWarning("Unable to open fleet inventory with an empty pilot roster.");
			return;
		}

		if (_fleetInventoryHintOpen)
		{
			_fleetInventoryHintOpen = false;
			Session.Instance.HintDialogHost.CloseHint();
		}

		_pilotSheet.Open(run, pilot.Id, showInventory: true);
	}

	private void OnPilotSheetRequested(string pilotId) =>
		TryOpenPilotSheet(pilotId);

	private bool TryOpenPilotSheet(string pilotId)
	{
		var run = Session.Instance.Run;
		if (!run.PilotRegistry.TryGet(pilotId, out var pilot))
		{
			GD.PushWarning($"Unable to open character sheet for unknown pilot '{pilotId}'.");
			return false;
		}

		_pilotSheet.Open(run, pilot.Id, showInventory: _pilotSheet.IsOpen ? null : false);
		return true;
	}

	private void OnPilotDismissRequested(string pilotId)
	{
		var run = Session.Instance.Run;
		if (!run.TryDismissPilot(pilotId))
		{
			GD.PushWarning($"Unable to dismiss pilot '{pilotId}'.");
			return;
		}

		_pilotSheet.Close();
	}

	private void OnPilotSkillLearnRequested(string pilotId, EPilotSkillId skillId)
	{
		var run = Session.Instance.Run;
		if (!run.TryLearnPilotSkill(pilotId, skillId))
		{
			GD.PushWarning($"Pilot '{pilotId}' cannot learn skill '{skillId}'.");
			return;
		}

		TryOpenPilotSheet(pilotId);
	}

	private void OnPilotIdentityEdited(string pilotId, string name, string nickname)
	{
		if (!Session.Instance.Run.TryUpdatePilotIdentity(pilotId, name: name, nickname: nickname))
		{
			GD.PushWarning($"Could not update identity for pilot '{pilotId}'.");
			return;
		}
		_playerFleetHud.Sync(Session.Instance.Run);
		TryOpenPilotSheet(pilotId);
	}

	private void OnPilotPaletteRandomizeRequested(string pilotId)
	{
		if (!Session.Instance.Run.TryRandomizePilotPortraitPalette(pilotId))
			return;
		_playerFleetHud.Sync(Session.Instance.Run);
		TryOpenPilotSheet(pilotId);
	}

	private void OnErrorReportRequested(string summary, string technicalDetails) =>
		_reportIssueDialog.Open("star-map", summary, technicalDetails);

	private void SyncObjectives()
	{
		if (!_objectivesHud.Visible)
			return;

		var objectives = ObjectivesCollector.Collect(_orchestrator.Map, State.PlayerFleetUnitId);
		_objectivesHud.Sync(objectives);
		PresentLandmarkHint(objectives);
	}

	private void PresentLandmarkHint(IReadOnlyList<ActiveObjective> objectives)
	{
		if (_fleetInventoryHintOpen)
			return;

		var run = Session.Instance.Run;
		if (!objectives.Any(objective => objective.Id == StoryObjective.FirstContractId))
			return;

		if (!_objectivesHud.TryGetFirstEntryScreenPosition(out var entryPosition))
			return;

		var hintPosition = entryPosition + new Vector2(-HintGap, 0f);
		if (ReferenceEquals(_landmarkHintPresentedFor, run))
		{
			if (_landmarkHintOpen)
				Session.Instance.HintDialogHost.MoveHint(hintPosition);
			return;
		}

		if (!GameSettings.ReadShowHints())
			return;

		if (!Session.Instance.HintDialogHost.ShowHint(
			HintsCopy.LandmarkObjective,
			hintPosition,
			new Vector2(1f, 0f)))
			return;

		_landmarkHintPresentedFor = run;
		_landmarkHintOpen = true;
	}

	private void PresentFleetInventoryHint()
	{
		var run = Session.Instance.Run;
		var count = run.ItemInventory.StashCoresOwnedBy(State.PlayerFleetUnitId).Count;
		if (!ReferenceEquals(_fleetInventoryHintRun, run))
		{
			_fleetInventoryHintRun = run;
			_fleetInventoryHintStashCount = count;
			return;
		}

		var firstItemReceived = _fleetInventoryHintStashCount == 0 && count > 0;
		if (!firstItemReceived)
			_fleetInventoryHintStashCount = count;

		if (!_playerFleetHud.TryGetFleetInventoryScreenPosition(out var buttonEdge))
			return;

		var hintPosition = buttonEdge + new Vector2(HintGap, 0f);
		if (ReferenceEquals(_fleetInventoryHintPresentedFor, run))
		{
			if (_fleetInventoryHintOpen)
				Session.Instance.HintDialogHost.MoveHint(hintPosition);
			return;
		}

		if (!firstItemReceived || !GameSettings.ReadShowHints())
			return;

		_landmarkHintOpen = false;
		if (!Session.Instance.HintDialogHost.ShowHint(HintsCopy.FleetInventory, hintPosition))
			return;

		_fleetInventoryHintPresentedFor = run;
		_fleetInventoryHintOpen = true;
		_fleetInventoryHintStashCount = count;
	}

	private void SyncTravelFuelStatus()
	{
		var map = _orchestrator.Map;
		var playerId = State.PlayerFleetUnitId;
		var runtime = _orchestrator.RuntimeFor(playerId);
		var fuel = map.PlayerResources.GetBalance(ResourceId.Fuel);
		var pendingPath = _orchestrator.PlayerAgent?.PendingCourse?.Path;
		var estimate = TravelFuelEffects.EstimateRemainingFuelUnits(
			map,
			runtime,
			playerId,
			pendingPath);
		var starving = fuel == 0
			&& map.FleetRegistry.TryGet(playerId, out var fleet)
			&& fleet.State.Travel is FleetTravel.Journey;
		_resourceHud.PresentTravelFuelStatus(fuel, estimate, starving);
	}
}
