using Godot;
using GrimSpace.Application;
using GrimSpace.Components;
using GrimSpace.Presentation.Menu;
using GrimSpace.Core.Actions;
using GrimSpace.Education;
using GrimSpace.Math.Grid;
using GrimSpace.Run;
using GrimSpace.Run.Persistence;
using GrimSpace.Tutorials;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Poi.Concrete;
using GrimSpace.World.StarSystem.Presentation.Atmosphere;
using GrimSpace.World.StarSystem.Presentation.Camera;
using GrimSpace.World.StarSystem.Presentation.Director;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Presentation.Map;
using GrimSpace.World.StarSystem.Presentation.Picking;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Vision;
using UnitType = GrimSpace.World.StarSystem.Units.EType;
using EngagementPhase = GrimSpace.World.StarSystem.Units.EEngagementPhase;
using FleetTravel = GrimSpace.World.StarSystem.Units.FleetTravel;
#if DEBUG
using GrimSpace.Presentation.Dev;
#endif

namespace GrimSpace.World.StarSystem.Presentation.Scene;

public partial class MapController : Node3D
{
	private const float SecondsPerTick = 1f / StrategicEconomyConfig.StrategicTicksPerSecond;
	private static readonly float[] SpeedOptions = [1f, 2f, 4f];

	private MapView _view = null!;
	private NavigationLandmarksView _landmarks = null!;
	private WreckageView _wreckage = null!;
	private RoutesView _routes = null!;
	private UnitsView _units = null!;
	private CourseView _course = null!;
	private MapCamera _camera = null!;
	private HudTooltipCard _tooltip = null!;
	private MapTimeControls _timeControls = null!;
	private CanvasLayer _uiLayer = null!;
	private StrategicHud _strategicHud = null!;
	private EngagementController _engagement = null!;
	private DeliveryTurnInDialogPresenter _deliveryMeetingDialog = null!;
	private MapSceneBinding _mapBinding = null!;
	private MerchantPresenter _leadSaleMerchant = null!;
	private WreckController _wreck = null!;
	private WorldEventController _worldEvent = null!;
	private IDisposable _deliveryMeetingSubscription = null!;
	private IDisposable _pursuitChangedSubscription = null!;
	private TutorialPresentationBinding? _mapTutorialBinding;
	private DealerOpening? _opening;
	private IWorldFocus _worldFocus = null!;
	private IWorldIndicator _worldIndicator = null!;
	private WorldLinkNavigator? _objectivesLinks;
	private PoiContractOverlay _poiContractOverlay = null!;
	private StarMapPauseMenuOverlay _pauseMenu = null!;
	private RunOverHudOverlay _runOverHud = null!;

	private StarSystemOrchestrator _orchestrator = null!;
	private UserIntentTranslator _intentTranslator = null!;
	private WorldMapDirector _director = null!;
	private readonly CinematicPresentationMode _cinematicMode = new();
	private FacadePresentationMode _facadeMode = null!;
	private float _tickAccumulator;
	private float _unreachableFlashTimer;
	private bool _staleWaitingForPlayerInputReported;
	private string? _syncedDockedPoiId;
	private bool _hidePlayerBeacon;
	private bool _revealAllUnits;
	private ESimMode _pauseMenuPreviousSimMode;
	private bool _pausedForRosterModal;
	private bool _advanceDuringMoveExit;
	private string? _settledPresentationModeId;
	private IReadOnlySet<string> _playerVisibleFleetIds = new HashSet<string>(StringComparer.Ordinal);
#if DEBUG
	private PerformanceBenchmark? _benchmark;
	private string? _benchmarkPhase;
#endif

	public override void _Ready()
	{
		if (Session.Instance.Run.ActiveBattle is not null)
		{
			Callable.From(() => Session.Instance.ChangeSceneToFile("res://scenes/battle.tscn")).CallDeferred();
			return;
		}

		_view = GetNode<MapView>("MapView");
		_landmarks = GetNode<NavigationLandmarksView>("NavigationLandmarksView");
		_wreckage = GetNode<WreckageView>("WreckageView");
		_routes = GetNode<RoutesView>("RoutesView");
		_units = GetNode<UnitsView>("UnitsView");
		_course = GetNode<CourseView>("CourseView");
		_camera = GetNode<MapCamera>("CameraPivot/SpringArm3D/Camera3D");

		_uiLayer = GetNode<CanvasLayer>("UI");
		_tooltip = new HudTooltipCard();
		var tooltipLayer = new CanvasLayer { Layer = 30 };
		AddChild(tooltipLayer);
		tooltipLayer.AddChild(_tooltip);
		_timeControls = GetNode<MapTimeControls>("UI/MapTimeControls");
		_strategicHud = GetNode<StrategicHud>("StrategicHud");

		_orchestrator = Session.Instance.Run.StarSystem;
		_orchestrator.RefreshPlayerAgent();
		Session.Instance.RegisterAutosaveContext(
			() => null,
			() => new SaveGateState(
				HasActiveRun: true,
				StrategicWaitingForPlayerInput: _orchestrator.Map.WaitingForPlayerInput,
				StrategicResolvingAction: _orchestrator.IsResolvingInputAction,
				StrategicHasUncommittedPlayerBatch: _orchestrator.PlayerAgent?.HasPendingAction == true,
				BattleResolving: false,
				BattleReplaying: false,
				SceneTransitioning: false));

		// Below StrategicHud (layer 10) so the roster stays draggable above the modal backdrop.
		var engagementLayer = new CanvasLayer { Layer = 9 };
		AddChild(engagementLayer);
		var engagementHud = new EngagementHudOverlay();
		engagementLayer.AddChild(engagementHud);
		var deployment = new DeploymentSlots();
		_strategicHud.PlayerFleet.Deployment = deployment;
		_engagement = new EngagementController(
			engagementHud,
			deployment,
			slots => slots.Reset(Session.Instance.Run),
			pilotIds => EngagementQueries.TryGetPendingPlayerEngagement(
				_orchestrator.Map,
				State.PlayerFleetUnitId,
				out var pending,
				pilotIds)
					? pending
					: null,
			pilotIds => _orchestrator.PlayerAgent!.TryEnqueue(
				[new EngageAction(State.PlayerFleetUnitId, pilotIds)]),
			() => _orchestrator.PlayerAgent!.TryEnqueue(
				[new FleeAction(State.PlayerFleetUnitId)]),
			sync => WorldEventController.Join(
				_orchestrator.Subscribe<ReachContactAction>(_ => sync()),
				_orchestrator.Subscribe<ReachWreckageAction>(_ => sync())),
			pilotIds => Session.Instance.Run.PreparePendingBattle(pilotIds),
			_strategicHud.PresentSystemError);
		_deliveryMeetingDialog = new DeliveryTurnInDialogPresenter(_uiLayer, _orchestrator);
		_mapBinding = new MapSceneBinding(
			_orchestrator,
			_strategicHud.PresentInsufficientFunds,
			_strategicHud.PresentSystemError);
		_leadSaleMerchant = new MerchantPresenter(_uiLayer, _mapBinding, () => { });
		_deliveryMeetingSubscription = _orchestrator.Subscribe<ReachContactAction>(OnReachContact);

		var wreckHud = new WreckHudOverlay();
		_uiLayer.AddChild(wreckHud);
		_wreck = new WreckController(
			wreckHud,
			() => WreckageQueries.TryGetPendingPlayerWreckDecision(
				_orchestrator.Map,
				State.PlayerFleetUnitId,
				out var pending)
					? pending
					: null,
			() =>
			{
				var contractId = _orchestrator.Map.StateOf(State.PlayerFleetUnitId).PendingWreckContractId;
				return !string.IsNullOrEmpty(contractId)
					&& _orchestrator.PlayerAgent!.TryEnqueue(
						[new InvestigateWreckageAction(State.PlayerFleetUnitId, contractId)]);
			},
			() => _orchestrator.PlayerAgent!.TryEnqueue(
				[new LeaveWreckageAction(State.PlayerFleetUnitId)]),
			sync => _orchestrator.Subscribe<ReachWreckageAction>(_ => sync()),
			_strategicHud.PresentSystemError);
		var worldEventHud = new WorldEventHudOverlay();
		_uiLayer.AddChild(worldEventHud);
		_worldEvent = new WorldEventController(
			worldEventHud,
			() => _orchestrator.Map.PendingWorldEvent,
			action => _orchestrator.PlayerAgent!.TryEnqueue([action]),
			sync => WorldEventController.Join(
				_orchestrator.Subscribe<AsteroidImpactAction>(_ => sync()),
				_orchestrator.Subscribe<DriftSalvageFoundAction>(_ => sync()),
				_orchestrator.Subscribe<DistressCallReceivedAction>(_ => sync()),
				_orchestrator.Subscribe<CompulsiveStakeDemandedAction>(_ => sync()),
				_orchestrator.Subscribe<PotshotReportedAction>(_ => sync()),
				_orchestrator.Subscribe<DebrisDetourReportedAction>(_ => sync())),
			_strategicHud.PresentSystemError);
		_intentTranslator = new UserIntentTranslator(
			_orchestrator.PlayerAgent!,
			ResolveMoveDestination,
			() => ResolveInteractiveTarget(GetViewport().GetMousePosition()),
			() => ResolveInteractiveTargetForClick(GetViewport().GetMousePosition()));
		_timeControls.PausePressed += HandlePauseRequest;
		_timeControls.SpeedPressed += CycleSpeed;
		_pursuitChangedSubscription =
			_orchestrator.Subscribe<Record<FleetPursuitChanged>>(OnFleetPursuitChanged);
		_timeControls.SetEnemyInPursuit(IsPlayerBeingPursued());

		_pauseMenu = new StarMapPauseMenuOverlay();
		_pauseMenu.ContinueRequested += ClosePauseMenu;
		_pauseMenu.SaveRequested += SaveGame;
		_pauseMenu.MainMenuRequested += ReturnToMainMenu;
		_pauseMenu.ApplyTheme(MenuUi.Theme);
		_uiLayer.AddChild(_pauseMenu);

		_runOverHud = new RunOverHudOverlay();
		_runOverHud.MainMenuRequested += AcknowledgeRunOver;
		_uiLayer.AddChild(_runOverHud);
		Session.Instance.Run.RunOverChanged += OnRunOverChanged;
		if (Session.Instance.Run.IsRunOver)
			PresentRunOver();

		var world = _orchestrator.Map;
		var halfX = world.Width * MapMapping.WorldUnitsPerPoint * 0.5f;
		var halfZ = world.Height * MapMapping.WorldUnitsPerPoint * 0.5f;
		var atmosphere = MapAtmosphereSettings.Default;

		var backdrop = new MapBackdrop();
		backdrop.Build(atmosphere);
		AddChild(backdrop);
		MoveChild(backdrop, 0);

		_view.ConfigureAtmosphere(atmosphere);
		_view.Build(world);
		_landmarks.Build(world);

		var star = world.PointsOfInterest.OfType<Star>().First();
		MapStarLighting.Configure(
			GetNode<DirectionalLight3D>("DirectionalLight3D"),
			GetNode<DirectionalLight3D>("FillDirectionalLight3D"),
			star,
			world.Width,
			world.Height,
			atmosphere);
		_routes.Build(world);
		_units.Build(world, Session.Instance.Run.FleetFlagId);
		_course.Build(world);
		_camera.Configure(Vector3.Zero, halfX, halfZ);

		var fadeOverlay = GetNode<ColorRect>("UI/FadeOverlay");
		var presentationContext = new MapPresentationContext
		{
			Map = () => _orchestrator.Map,
			ResolvePlayerTravelSample = ResolvePlayerTravelSample,
			ResolveDockedPoiId = () => ResolveDockedPoiId(_orchestrator.Map),
			CanAccessFacilities = () => !IsBlockingModalOpen(),
			ViewportSize = () =>
			{
				var size = GetViewport().GetVisibleRect().Size;
				return (size.X, size.Y);
			},
			Camera = _camera,
			ResolveCameraPose = () => _camera.CurrentPose,
			IsCameraAnimating = () => _camera.IsAnimating,
			ApplyCameraDistanceDelta = delta => _camera.ApplyDistanceDelta(delta),
			View = _view,
			BoundsHalfX = halfX,
			BoundsHalfZ = halfZ,
			ApplyLimits = limits => _camera.ApplyLimits(limits),
			SetOcclusionEnabled = enabled => _camera.SetOcclusionEnabled(enabled),
			SnapToPose = (pose, limits) => _camera.SnapToPose(pose, limits),
			TweenToPose = (pose, limits, onComplete) => _camera.TweenToPose(pose, limits, onComplete),
			SetPlayerBeaconHidden = SetPlayerBeaconHidden,
		};
		_director = new WorldMapDirector(presentationContext);
		_facadeMode = new FacadePresentationMode(
			_uiLayer,
			fadeOverlay,
			() => _director.TryExit(FacadePresentationMode.ModeId));
		_facadeMode.FacilityEntered += OnFacilityEntered;
		_director.RegisterMode(_cinematicMode);
		_director.RegisterMode(new OverviewPresentationMode());
		_director.RegisterMode(_facadeMode);
		Session.Instance.DevMenu.SetMapActions(
			CanUseMapDevMenu,
			RevealAllUnits);

		_poiContractOverlay = new PoiContractOverlay();
		_poiContractOverlay.Configure(
			_camera,
			_view,
			() => _orchestrator.Map,
			() => ShowOverviewIcons && !IsBlockingModalOpen());
		_uiLayer.AddChild(_poiContractOverlay);

		_worldFocus = new MapWorldFocus(
			_camera,
			() => _orchestrator.Map,
			CommittedPositionOf,
			onReady => _director.PrepareForFocus(onReady).Succeeded,
			IsPlayerFleetVisible);
		var worldIndicators = new MapWorldIndicators();
		worldIndicators.Configure(
			() => _orchestrator.Map,
			CommittedPositionOf,
			() => _director.CurrentModeId is CinematicPresentationMode.ModeId
				or OverviewPresentationMode.ModeId,
			() => new WorldArrowIndicator(),
			IsPlayerFleetVisible);
		AddChild(worldIndicators);
		_worldIndicator = worldIndicators;
		_objectivesLinks = new WorldLinkNavigator(_worldFocus, _worldIndicator);
		_strategicHud.Objectives.LandmarkLinkClicked += OnObjectiveLandmarkLinkClicked;

		if (Session.Instance.Run.IsRunOver)
			return;

		if (Session.Instance.Run.TutorialState?.DealerPaymentPending == true)
		{
			_opening = new DealerOpening();
			_opening.DealerGone += () => _camera.ApplyInputPolicy(_director.EffectiveInputPolicy, false);
			_opening.ZoomRequested += direction => _camera.ApplyDistanceDelta(
				MapZoomNavigation.ProportionalStep(_camera.Distance, _cinematicMode.Limits, direction,
					MapZoomNavigation.LinearBandStepPolicy));
			_opening.Finished += FinishOpening;
			AddChild(_opening);
			_camera.SetManualInputEnabled(false);
			StartOpeningAfterCameraSetup();
		}
		else
			AttachMapTutorials();

		_orchestrator.PlayerAgent!.PlanningChanged += OnPlayerPlanningChanged;

		SyncTimeControls();
		if (MapNavigationContext.ReturnToFacade && MapNavigationContext.ActivePoiId is { } returnPoiId)
		{
			_director.SetInitialMode(
				FacadePresentationMode.ModeId,
				new FacadeEnterPayload(returnPoiId));
			MapNavigationContext.ClearReturnToFacade();
			_syncedDockedPoiId = returnPoiId;
		}
		else
			_director.SetInitialMode(CinematicPresentationMode.ModeId);

		_settledPresentationModeId = _director.CurrentModeId;
		if (ForcesStrategicPause(_settledPresentationModeId))
			_orchestrator.SetStepped();
		RefreshPlayerVisibleFleets(0f);
		TryAutoEnterDockedFacade();
		_units.Sync(_orchestrator, 0f, IsPlayerFleetVisible, _hidePlayerBeacon);
		UpdateFleetPresentation();
		_wreckage.Sync(_orchestrator.Map, _orchestrator.RuntimeFor, 0f);
#if DEBUG
		_benchmark = PerformanceBenchmark.Start(this, "starmap", () => new Dictionary<string, double>
		{
			["seed"] = _orchestrator.Map.Seed,
			["fleets"] = _orchestrator.Map.FleetRegistry.Ids.Count(),
			["visibleFleets"] = _revealAllUnits
				? _orchestrator.Map.FleetRegistry.Ids.Count() : _playerVisibleFleetIds.Count,
			["cameraDistance"] = _camera.Distance,
			["cameraPitch"] = _camera.CurrentPose.Pitch,
			["cameraYaw"] = _camera.CurrentPose.Yaw,
			["simulationRunning"] = _orchestrator.IsRunning ? 1 : 0,
		});
#endif
	}

	private async void StartOpeningAfterCameraSetup()
	{
		// Let the spring arm place the camera before projecting the approach.
		var tree = GetTree();
		await ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
		await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		if (IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion())
			_opening?.Start(Session.Instance.Run, _camera, _strategicHud, ResolvePlayerTravelSample().WorldPosition);
	}

	private void FinishOpening()
	{
		_opening = null;
		_strategicHud.Objectives.Show();
		_camera.ApplyInputPolicy(_director.EffectiveInputPolicy, IsBlockingModalOpen());
		AttachMapTutorials();
		TryAutoEnterDockedFacade();
	}

	private void AttachMapTutorials()
	{
		if (!ShouldInitializeTutorials())
			return;

		var run = Session.Instance.Run;
		if (run.Tutorials is null)
			run.ConfigureTutorials(true);
		if (run.Tutorials is not { } tutorials)
			return;

		var host = Session.Instance.TutorialDialogHost;
		host.ApplyMapLayout();
		tutorials.EnsureContractObservation();
		tutorials.FlowCompleted += OnTutorialFlowCompleted;
		tutorials.ReconcileFromWorldState(cancelBattleFlowWhenOffBattlefield: true);
		tutorials.PresentGraduationIfPending();
		_mapTutorialBinding = new TutorialPresentationBinding(
			tutorials,
			host.Dialog,
			new WorldLinkNavigator(_worldFocus, _worldIndicator));
		_mapTutorialBinding.Attach();
	}

	public override void _Process(double delta)
	{
		if (Session.Instance.Run.IsRunOver)
			return;

		_view.SetCameraDistance(_camera.Distance);
		if (_opening is not null)
		{
			UpdateFleetPresentation();
			return;
		}
		SyncRosterModalPause();

		if (_orchestrator.CanAdvance && (!_director.IsTransitioning || _advanceDuringMoveExit))
			AdvanceSimulation(delta);
		if (!_director.IsTransitioning)
			_advanceDuringMoveExit = false;

		if (Session.Instance.Run.IsRunOver)
			return;

		var world = _orchestrator.Map;
		ReportStaleWaitingForPlayerInputInvariant(world);
		_camera.ApplyInputPolicy(_director.EffectiveInputPolicy, IsBlockingModalOpen());
		var tickFraction = _tickAccumulator / SecondsPerTick;
		RefreshPlayerVisibleFleets(tickFraction);
		_wreckage.Sync(world, _orchestrator.RuntimeFor, tickFraction);
		if (_unreachableFlashTimer > 0f)
			_unreachableFlashTimer = Mathf.Max(0f, _unreachableFlashTimer - (float)delta);
		_course.Sync(_orchestrator, _unreachableFlashTimer > 0f, tickFraction);
		SyncTimeControls();
		_director.Update(delta);
#if DEBUG
		if (_benchmark is not null)
		{
			var phase = _director.IsTransitioning
				? $"transition-from-{_director.CurrentModeId}"
				: _director.CurrentModeId ?? "unknown";
			if (phase != _benchmarkPhase)
			{
				_benchmark.MarkPhase(phase);
				_benchmarkPhase = phase;
			}
		}
#endif
		SyncSettledPresentationMode();
		SyncDockedFacadePresentation();
		_units.Sync(_orchestrator, tickFraction, IsPlayerFleetVisible, _hidePlayerBeacon);
		UpdateFleetPresentation();

		var hoveredControl = GetViewport().GuiGetHoveredControl();
		if (!_director.EffectiveInputPolicy.AllowsStrategicHover
			|| IsBlockingModalOpen()
			|| hoveredControl is not null)
		{
			ClearStrategicHover();
			PresentUiTooltip(hoveredControl);
			return;
		}

		PresentUiTooltip(null);
		var screen = GetViewport().GetMousePosition();
		var target = ResolveInteractiveTarget(screen, tickFraction);
		var unitHover = target.Unit;
		_units.SetHovered(unitHover?.UnitId);
		Input.SetDefaultCursorShape(
			unitHover is null ? Input.CursorShape.Arrow : Input.CursorShape.PointingHand);
		var wreckContractId = target.WreckContractId;
		var landmarkId = target.LandmarkId;
		var dockHover = target.Dock;
		var poiId = target.PoiId;
		_wreckage.SetHovered(wreckContractId);
		_landmarks.SetHovered(landmarkId);
		_view.SetHovered(poiId);
		if (target.Kind == MapInteractiveTargetKind.SelfClickNoOp
			&& IsPlayerFleetVisible(State.PlayerFleetUnitId))
		{
			_tooltip.Present(Session.Instance.Run.FleetName, screen);
			return;
		}

		UpdateTooltip(world, poiId, landmarkId, dockHover, unitHover, wreckContractId, screen);
	}

	private void ClearStrategicHover()
	{
		_units.SetHovered(null);
		_wreckage.SetHovered(null);
		_landmarks.SetHovered(null);
		_view.SetHovered(null);
		Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
		_tooltip.Visible = false;
	}

	private void PresentUiTooltip(Control? hoveredControl)
	{
		// HudTooltipHost uses Godot's native _MakeCustomTooltip; leave those alone.
		if (HoveredControlUsesGodotTooltip(hoveredControl))
		{
			_tooltip.Visible = false;
			return;
		}

		var tooltipText = GetUiTooltipText(hoveredControl);
		if (string.IsNullOrWhiteSpace(tooltipText))
		{
			_tooltip.Visible = false;
			return;
		}

		_tooltip.Present(tooltipText, GetViewport().GetMousePosition());
	}

	private static string? GetUiTooltipText(Control? hoveredControl)
	{
		for (var current = hoveredControl; current is not null; current = current.GetParent() as Control)
		{
			if (current is HudTooltipHost)
				return null;
			if (current.HasMeta(HudTooltipCard.TooltipMetadataKey))
				return current.GetMeta(HudTooltipCard.TooltipMetadataKey).AsString();
		}

		return null;
	}

	private static bool HoveredControlUsesGodotTooltip(Control? hoveredControl)
	{
		for (var current = hoveredControl; current is not null; current = current.GetParent() as Control)
		{
			if (current is HudTooltipHost)
				return true;
		}

		return false;
	}

	public override void _ExitTree()
	{
		Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
		if (_runOverHud is not null)
			Session.Instance.Run.RunOverChanged -= OnRunOverChanged;
		Session.Instance.ClearAutosaveContext();
		Session.Instance.DevMenu.ClearMapActions();
		if (_orchestrator.PlayerAgent is not null)
			_orchestrator.PlayerAgent.PlanningChanged -= OnPlayerPlanningChanged;
		_engagement.Dispose();
		_mapBinding.Dispose();
		_deliveryMeetingSubscription.Dispose();
		_pursuitChangedSubscription.Dispose();
		_wreck.Dispose();
		_worldEvent.Dispose();
		if (Session.Instance.Run.Tutorials is { } tutorials)
			tutorials.FlowCompleted -= OnTutorialFlowCompleted;
		_mapTutorialBinding?.Dispose();
		_mapTutorialBinding = null;
		if (_objectivesLinks is not null)
		{
			_strategicHud.Objectives.LandmarkLinkClicked -= OnObjectiveLandmarkLinkClicked;
			_objectivesLinks.Dispose();
			_objectivesLinks = null;
		}
		base._ExitTree();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_pauseMenu.TryHandleInput(@event))
		{
			GetViewport().SetInputAsHandled();
			return;
		}

		if (_strategicHud.TryHandleInput(@event)
			|| _deliveryMeetingDialog.TryHandleInput(@event)
			|| _leadSaleMerchant.TryHandleInput(@event)
			|| _engagement.TryHandleInput(@event)
			|| _wreck.TryHandleInput(@event)
			|| _worldEvent.TryHandleInput(@event))
		{
			GetViewport().SetInputAsHandled();
			return;
		}

		if (IsBlockingModalOpen())
		{
			GetViewport().SetInputAsHandled();
			return;
		}

		if (_director.FilterInput(@event))
		{
			if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
				GetViewport().SetInputAsHandled();
			return;
		}

		if (@event.IsActionPressed("map_zoom_in", false, true)
			|| @event.IsActionPressed("map_zoom_out", false, true))
		{
			if (GetViewport().GuiGetHoveredControl() is not null)
				return;

			var direction = @event.IsActionPressed("map_zoom_in", false, true) ? 1 : -1;
			_director.OnWheelZoom(direction);
			GetViewport().SetInputAsHandled();
			return;
		}

		if (@event is InputEventMouseButton { Pressed: true } wheel
			&& wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
		{
			if (GetViewport().GuiGetHoveredControl() is not null)
				return;

			if (!_director.EffectiveInputPolicy.AllowsWheelZoom)
				return;

			var direction = wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1;
			_director.OnWheelZoom(direction);
			GetViewport().SetInputAsHandled();
			return;
		}

		if (@event is InputEventMouseButton mouseButton)
		{
			if (GetViewport().GuiGetHoveredControl() is not null)
				return;

			if (mouseButton.ButtonIndex == MouseButton.Left)
			{
				if (TryEnterDockedFacadeFromClick(mouseButton))
				{
					GetViewport().SetInputAsHandled();
					return;
				}

				if (_intentTranslator.TryHandleMouseButton(mouseButton, out var unreachable))
				{
					if (unreachable)
						_unreachableFlashTimer = 0.6f;

					GetViewport().SetInputAsHandled();
				}

				return;
			}
		}

		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;

		switch (key.Keycode)
		{
			case Key.Escape:
				GetViewport().SetInputAsHandled();
				TogglePauseMenu();
				break;
		}

		if (@event.IsActionPressed("map_pause", false, true))
		{
			HandlePauseRequest();
			GetViewport().SetInputAsHandled();
			return;
		}

		if (@event.IsActionPressed("map_cycle_speed", false, true))
		{
			CycleSpeed();
			GetViewport().SetInputAsHandled();
			return;
		}

		switch (key.Keycode)
		{
			case Key.F when key.ShiftPressed:
				_landmarks.ShowNavigationFootprints = !_landmarks.ShowNavigationFootprints;
				GetViewport().SetInputAsHandled();
				break;
			case Key.B when key.ShiftPressed:
				_landmarks.ShowLocalBounds = !_landmarks.ShowLocalBounds;
 				GetViewport().SetInputAsHandled();
 				 			break;
			case Key.L when key.ShiftPressed:
				_landmarks.LandmarksVisible = !_landmarks.LandmarksVisible;
				GetViewport().SetInputAsHandled();
				break;
		}
	}

	private bool IsBlockingModalOpen() =>
		_opening is not null
		|| _pauseMenu.Visible
		|| _pauseMenu.IsReportDialogOpen
		|| _pauseMenu.IsSettingsOpen
		|| _strategicHud.IsBlockingModalOpen
		|| (_deliveryMeetingDialog?.IsOpen ?? false)
		|| (_leadSaleMerchant?.IsOpen ?? false)
		|| (_engagement?.IsOpen ?? false)
		|| (_wreck?.IsOpen ?? false)
		|| (_worldEvent?.IsOpen ?? false)
		|| (_runOverHud?.IsOpen ?? false);

	private void TogglePauseMenu()
	{
		if (_pauseMenu.Visible)
		{
			ClosePauseMenu();
			return;
		}

		_pauseMenuPreviousSimMode = _orchestrator.SimMode;
		_pauseMenu.Visible = true;
		_orchestrator.SetStepped();
	}

	private void ClosePauseMenu()
	{
		_pauseMenu.Visible = false;
		if (_pauseMenuPreviousSimMode == ESimMode.Running)
			_orchestrator.SetRunning();
		else
			_orchestrator.SetStepped();
	}

	private void SaveGame()
	{
		var result = Session.Instance.TrySaveBeforeLeavingRun();
		if (result == GrimSpace.Run.Persistence.SaveStorageResult.Success)
			_pauseMenu.ShowSaveConfirmation();
		else
		{
			_pauseMenu.ShowSaveFailure();
			GD.PrintErr($"Failed to save game: {result}");
		}
	}

	private void ReturnToMainMenu()
	{
		var result = Session.Instance.TrySaveBeforeLeavingRun();
		if (result != SaveStorageResult.Success)
		{
			_pauseMenu.ShowSaveFailure();
			GD.PrintErr($"Failed to save game before returning to main menu: {result}");
			return;
		}
		Session.Instance.ChangeSceneToFile("res://scenes/main.tscn");
	}

	private void OnRunOverChanged() => PresentRunOver();

	private void PresentRunOver()
	{
		_orchestrator.SetStepped();
		_runOverHud.Open(Session.Instance.Run.CaptureStatisticsSummary());
	}

	private void AcknowledgeRunOver()
	{
		Session.Instance.Run.RunOverChanged -= OnRunOverChanged;
		Session.Instance.ClearAutosaveContext();
		var result = Session.Instance.ClearSaveGame();
		if (result != SaveStorageResult.Success)
			GD.PrintErr($"Failed to clear save after run over: {result}");
		Session.Instance.ChangeSceneToFile("res://scenes/main.tscn");
	}

	private void ReportStaleWaitingForPlayerInputInvariant(StarMap world)
	{
		var stale = world.WaitingForPlayerInput && !IsBlockingModalOpen();
		if (stale && !_staleWaitingForPlayerInputReported)
		{
			GD.PushWarning(
				"StarMap.WaitingForPlayerInput is true but no blocking modal is open.");
			_staleWaitingForPlayerInputReported = true;
		}
		else if (!stale)
			_staleWaitingForPlayerInputReported = false;
	}

	private void AdvanceSimulation(double delta)
	{
		_tickAccumulator += (float)delta * SpeedOptions[Session.Instance.StarMapSpeedIndex];
		while (_tickAccumulator >= SecondsPerTick && _orchestrator.CanAdvance)
		{
			_tickAccumulator -= SecondsPerTick;
			_orchestrator.AdvanceTick();
			if (!_orchestrator.CanAdvance)
			{
				_tickAccumulator = 0f;
				break;
			}
		}
	}

	private Coord CommittedPositionOf(string unitId) =>
		_orchestrator.CommittedPositionOf(unitId, _tickAccumulator / SecondsPerTick);

	private bool IsPlayerFleetVisible(string fleetId) =>
		_revealAllUnits || _playerVisibleFleetIds.Contains(fleetId);

	private bool ShowOverviewIcons =>
		!_director.IsTransitioning && _director.CurrentModeId == OverviewPresentationMode.ModeId;

	private void UpdateFleetPresentation()
	{
		var limits = _cinematicMode.Limits;
		var scale = Mathf.Lerp(1f, 1.5f, Mathf.Clamp(
			Mathf.InverseLerp(limits.MinDistance, limits.MaxDistance, _camera.Distance), 0f, 1f));
		_units.SetFleetPresentation(
			_orchestrator.Map, _camera, ShowOverviewIcons, scale);
	}

	private bool CanUseMapDevMenu() =>
		!_director.IsTransitioning && !(_director.CurrentMode?.IsBusy ?? false);

	private void RevealAllUnits()
	{
		_revealAllUnits = true;
		_units.Sync(
			_orchestrator,
			_tickAccumulator / SecondsPerTick,
			IsPlayerFleetVisible,
			_hidePlayerBeacon);
	}

	private void SetPlayerBeaconHidden(bool hidden)
	{
		_hidePlayerBeacon = hidden;
		var tickFraction = _tickAccumulator / SecondsPerTick;
		_units.Sync(_orchestrator, tickFraction, IsPlayerFleetVisible, hidden);
	}

	private void RefreshPlayerVisibleFleets(float tickFraction)
	{
		_playerVisibleFleetIds = FleetVisionQueries.VisibleTo(
			_orchestrator.Map,
			_orchestrator.PlayerId ?? "",
			_orchestrator.RuntimeFor,
			tickFraction);
	}

	private void OnPlayerPlanningChanged()
	{
		if (_orchestrator.PlayerAgent?.PendingCourse is null)
			return;

		if (_director.CurrentModeId == OverviewPresentationMode.ModeId)
		{
			if (GameSettings.AutoUnpauseOnMove && !IsBlockingModalOpen())
			{
				var wasTransitioning = _director.IsTransitioning;
				_director.OnPlayerMovement();
				if (!wasTransitioning && _director.IsTransitioning)
				{
					_advanceDuringMoveExit = true;
					_orchestrator.SetRunning();
				}
			}

			return;
		}

		if (GameSettings.AutoUnpauseOnMove
			&& _orchestrator.IsStepped
			&& !_director.IsTransitioning
			&& !ForcesStrategicPause(_director.CurrentModeId)
			&& !IsBlockingModalOpen())
			_orchestrator.SetRunning();

		_director.OnPlayerMovement();
	}

	private void OnReachContact(ReachContactAction action)
	{
		if (action.InitiatorId != State.PlayerFleetUnitId)
			return;

		switch (action.Intent)
		{
			case EContactIntent.DeliveryMeeting:
				_deliveryMeetingDialog.OpenMeeting(action.TargetId);
				break;
			case EContactIntent.BlackMarketMeeting:
				_leadSaleMerchant.OpenLeadSaleMeeting(action.TargetId);
				break;
		}
	}

	private void HandlePauseRequest()
	{
		if (ForcesStrategicPause(_director.CurrentModeId) && _orchestrator.IsStepped)
		{
			UnpauseToCinematic();
			return;
		}

		_orchestrator.TogglePause();
	}

	private void UnpauseToCinematic()
	{
		_orchestrator.SetRunning();
		if (ForcesStrategicPause(_director.CurrentModeId))
			_director.TryEnter(CinematicPresentationMode.ModeId);
	}

	private static bool ForcesStrategicPause(string? modeId) =>
		modeId is OverviewPresentationMode.ModeId or FacadePresentationMode.ModeId;

	private void SyncSettledPresentationMode()
	{
		if (_director.IsTransitioning)
			return;

		var currentModeId = _director.CurrentModeId;
		if (currentModeId == _settledPresentationModeId)
			return;

		var previousModeId = _settledPresentationModeId;
		_settledPresentationModeId = currentModeId;

		if (ForcesStrategicPause(currentModeId))
			_orchestrator.SetStepped();
		else if (ForcesStrategicPause(previousModeId))
		{
			if (previousModeId == OverviewPresentationMode.ModeId)
				ClearHyperlinkWorldIndicators();
			if (currentModeId == CinematicPresentationMode.ModeId
				&& !_strategicHud.IsBlockingModalOpen)
				_orchestrator.SetRunning();
		}
	}

	private void SyncRosterModalPause()
	{
		if (_strategicHud.IsBlockingModalOpen)
		{
			if (_pausedForRosterModal || !_orchestrator.IsRunning)
				return;

			_pausedForRosterModal = true;
			_orchestrator.SetStepped();
			return;
		}

		if (!_pausedForRosterModal)
			return;

		_pausedForRosterModal = false;
		if (_pauseMenu.Visible || ForcesStrategicPause(_director.CurrentModeId))
			return;

		_orchestrator.SetRunning();
	}

	private void ClearHyperlinkWorldIndicators()
	{
		_objectivesLinks?.ClearIndicator();
		_mapTutorialBinding?.ClearWorldLinkIndicator();
	}

	private PlayerTravelSample ResolvePlayerTravelSample()
	{
		var world = _orchestrator.Map;
		var unit = world.FleetRegistry.FleetOf(State.PlayerFleetUnitId);
		var tickFraction = _tickAccumulator / SecondsPerTick;
		var cachedPath = _orchestrator.RuntimeFor(State.PlayerFleetUnitId).CachedPath;
		if (unit.State.Travel is FleetTravel.Journey journey
			&& cachedPath is { } path)
		{
			var elapsed = world.Timeline.Clock.Current
				- journey.StartTick
				+ tickFraction;
			var route = RoundedTransitRoute.For(path)
				.SampleAtElapsed(elapsed, unit.State.SpeedPerTick);
			return MapPlayerTravelSample.Resolve(
				world.Width,
				world.Height,
				route.X,
				route.Z,
				route.TangentX,
				route.TangentZ,
				_orchestrator.PlayerAgent?.PendingCourse,
				unit.State.SpeedPerTick);
		}

		var continuousPosition = unit.State.PositionContinuousAt(
			world,
			cachedPath,
			tickFraction);
		if (continuousPosition is null)
		{
			var (position, tangent) = unit.State.PositionAt(world, cachedPath, tickFraction);
			return MapPlayerTravelSample.Resolve(
				world.Width,
				world.Height,
				position,
				tangent,
				_orchestrator.PlayerAgent?.PendingCourse,
				unit.State.SpeedPerTick);
		}

		return MapPlayerTravelSample.Resolve(
			world.Width,
			world.Height,
			continuousPosition,
			_orchestrator.PlayerAgent?.PendingCourse,
			unit.State.SpeedPerTick);
	}

	private void OnFacilityEntered(FacilityEntry entry)
	{
		_orchestrator.SetStepped();
		MapNavigationContext.EnterFacility(entry.PoiId, entry.Facility.Id);
		Session.Instance.ChangeSceneToFile(entry.Facility.ScenePath);
	}

	private void SyncTimeControls() =>
		_timeControls.Sync(_orchestrator.IsStepped, SpeedOptions[Session.Instance.StarMapSpeedIndex]);

	private void OnFleetPursuitChanged(Record<FleetPursuitChanged> record)
	{
		if (string.Equals(
			record.Value.TargetFleetId,
			State.PlayerFleetUnitId,
			StringComparison.Ordinal))
			_timeControls.SetEnemyInPursuit(record.Value.IsActive);
	}

	private bool IsPlayerBeingPursued() =>
		_orchestrator.Map.FleetRegistry.TryGet(State.PlayerFleetUnitId, out var player)
		&& player.State.CurrentEngagement is
		{
			Phase: EngagementPhase.None,
			HuntedBy: not null,
		};

	private void SyncDockedFacadePresentation()
	{
		if (_director.IsTransitioning)
			return;

		var dockedPoiId = ResolveDockedPoiId(_orchestrator.Map);
		if (dockedPoiId == _syncedDockedPoiId)
			return;

		_syncedDockedPoiId = dockedPoiId;
		if (dockedPoiId is null || IsBlockingModalOpen())
			return;

		if (_director.CurrentModeId is CinematicPresentationMode.ModeId or OverviewPresentationMode.ModeId)
			_director.TryEnterDockedFacade();
	}

	private void TryAutoEnterDockedFacade()
	{
		_syncedDockedPoiId = ResolveDockedPoiId(_orchestrator.Map);
		if (_syncedDockedPoiId is null || IsBlockingModalOpen())
			return;

		_director.TryEnterDockedFacade();
	}

	private bool TryEnterDockedFacadeFromClick(InputEventMouseButton mouseButton)
	{
		if (mouseButton.Pressed)
			return false;

		var target = ResolveInteractiveTarget(mouseButton.Position);
		var poiId = target.PoiId ?? target.Dock?.PoiId;
		if (poiId is null)
			return false;

		var dockedPoiId = ResolveDockedPoiId(_orchestrator.Map);
		if (dockedPoiId != poiId || IsBlockingModalOpen())
			return false;

		return _director.TryEnterDockedFacade();
	}

	private static string? ResolveDockedPoiId(StarMap world)
	{
		var player = world.FleetRegistry.FleetOf(State.PlayerFleetUnitId);
		return world.DockAt(player.State)?.PoiId;
	}

	private void CycleSpeed() =>
		Session.Instance.SetStarMapSpeedIndex(
			(Session.Instance.StarMapSpeedIndex + 1) % SpeedOptions.Length);

	private Coord ResolveMoveDestination(Coord picked)
	{
		var destination = _view.ResolveMoveDestination(picked);
		if (_orchestrator.Map.PathfindingTerrain.IsTraversable(destination))
			return destination;

		return _orchestrator.Map.PathfindingTerrain.NearestTraversable(destination)
			?? destination;
	}

	private void OnObjectiveLandmarkLinkClicked(string objectId)
	{
		if (_objectivesLinks is null)
			return;

		var result = _objectivesLinks.Follow(objectId);
		if (result is not WorldLinkNavigationResult.Followed)
			GD.PushWarning($"Objective landmark link '{objectId}' failed: {result.GetType().Name}.");
	}

	private static bool ShouldInitializeTutorials() =>
		GameSettings.ReadShowTutorials() || Session.Instance.Run.PendingTutorialGraduation;

	private static void OnTutorialFlowCompleted(TutorialFlow flow)
	{
		if (flow.Id != TutorialController.GraduationFlowId)
			return;

		var error = GameSettings.SaveShowTutorials(false);
		if (error != Error.Ok)
			GD.PushError($"Could not save tutorial setting: {error}");
	}

	private MapInteractiveTarget ResolveInteractiveTarget(Vector2 screen, float? tickFraction = null)
	{
		var world = _orchestrator.Map;
		var fraction = tickFraction ?? _tickAccumulator / SecondsPerTick;
		return MapInteractivePick.Resolve(new MapInteractivePick.Context(
			_camera,
			screen,
			MapPick.PickPoint(_camera, screen, world.Width, world.Height),
			_orchestrator,
			fraction,
			_units,
			_view,
			_landmarks,
			_wreckage,
			IsPlayerFleetVisible));
	}

	private MapInteractiveTarget ResolveInteractiveTargetForClick(Vector2 screen)
	{
		var world = _orchestrator.Map;
		var fraction = _tickAccumulator / SecondsPerTick;
		return MapInteractivePick.Resolve(new MapInteractivePick.Context(
			_camera,
			screen,
			MapPick.PickPoint(_camera, screen, world.Width, world.Height),
			_orchestrator,
			fraction,
			_units,
			_view,
			_landmarks,
			_wreckage,
			IsPlayerFleetVisible));
	}

	private void UpdateTooltip(
		StarMap world,
		string? poiId,
		string? landmarkId,
		MapView.DockHoverInfo? dockHover,
		UnitsView.UnitHoverInfo? unitHover,
		string? wreckContractId,
		Vector2 screen)
	{
		if (unitHover is not null)
		{
			var faction = unitHover.Faction == EFaction.Player
				? "Player"
				: FactionCatalog.DisplayName(unitHover.Faction);
			var unitClass = unitHover.Type switch
			{
				UnitType.CargoShuttle => "Cargo Shuttle",
				UnitType.ComplianceVessel when world.StateOf(unitHover.UnitId).RoutePatrol is not null => "Patrol Carrier",
				UnitType.ComplianceVessel => "Compliance Vessel",
				UnitType.ServiceVessel => "Service Vessel",
				UnitType.RepurposedMiner => "Repurposed Miner",
				UnitType.MiningBarge => "Mining Barge",
				UnitType.RefineryHauler => "Refinery Hauler",
				UnitType.ExportFreighter => "Export Freighter",
				UnitType.PlayerFleet => "Player Fleet",
				UnitType.PirateFleet => "Pirate Fleet",
				_ => throw new ArgumentOutOfRangeException(nameof(unitHover.Type), unitHover.Type, null),
			};
			_tooltip.Present($"Faction: {faction}\nClass: {unitClass}", screen);
			return;
		}

		if (wreckContractId is not null)
		{
			_tooltip.Present(_wreckage.TooltipFor(wreckContractId), screen);
			return;
		}

		if (landmarkId is not null)
		{
			_tooltip.Present(_landmarks.GetDisplayName(landmarkId) ?? landmarkId, screen);
			return;
		}

		if (dockHover is not null)
		{
			_tooltip.Present(dockHover.DisplayName, screen);
			return;
		}

		if (poiId is null)
		{
			_tooltip.Visible = false;
			return;
		}

		var poi = world.PointsOfInterest.First(p => p.Id == poiId);
		_tooltip.Present(poi.DisplayName, screen);
	}
}
