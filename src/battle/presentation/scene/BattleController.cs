using Godot;
using GrimSpace.Application;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Movement;
using GrimSpace.Battle.Player;
using GrimSpace.Core.Actions;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Camera;
using GrimSpace.Battle.Presentation.Domains.Move;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Interaction;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Targeting;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Run;
using GrimSpace.Run.Persistence;
using GrimSpace.Math.Grid;
using GrimSpace.Math.Camera;
using GrimSpace.Battle.Objectives;
using GrimSpace.Components;
using GrimSpace.Education;
using GrimSpace.Pilots;
using GrimSpace.Presentation.Support;
using GrimSpace.Tutorials;
using GrimSpace.Ui.Components;
using GrimSpace.Ui.Portraits;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.Presentation.Scene;
using GrimSpace.World.StarSystem.Presentation.Ui;
using StrategicIntentTranslator = GrimSpace.World.StarSystem.Presentation.Scene.UserIntentTranslator;
using RunState = GrimSpace.Run.State;

namespace GrimSpace.Battle.Presentation.Scene;

/// <summary>
/// Scene coordinator: owns presentation frame + interaction state, wires world views, HUD, and replay.
/// </summary>
/// 
/// TODO: _battle and _agents are signs of leaks, shouldn't be here
public partial class BattleController : Node3D
{
	private const double OpeningCameraHoldSeconds = 1.0;
	private const float ActivePlayerFocusDistance = 20f;
	private const float TutorialMoveFocusDistance = 10f;

	private BattleOrchestrator _battle = null!;
	private UserExecutionAgent _agent = null!;
	private PresentationFrameBuilder _frames = null!;
	private UserIntentTranslator _translator = null!;
	private ReplayDirector _replayDirector = null!;
	private TurnReplayPlayer _replayPlayer = null!;
	private BattleView _battleView = null!;
	private BoardAsteroidView _asteroidView = null!;
	private EnemyRangeTetherView _enemyRangeTether = null!;
	private PickedTargetMarksView _pickedTargetMarks = null!;
	private GoopHazardView _goopHazardView = null!;
	private AsteroidBeltsView _asteroidBeltsView = null!;
	private GravityWellsView _gravityWellsView = null!;
	private CryoPlumeView _ionStormView = null!;
	private BattleHud _battleHud = null!;
	private ReinforcementWarningView? _reinforcementWarning;
	private BattleTutorialAdapter? _battleTutorial;
	private Node3D _unitsRoot = null!;

	private GridView _gridView = null!;
	private AreaActionPreviewView _areaActionPreview = null!;
	private VoidBombPreviewView _voidBombPreview = null!;
	private AbilitySourcePickerView _abilitySourcePicker = null!;
	private SimulationModePresentation _simulationPresentation = null!;
	private SimulationBackdropView _simulationBackdrop = null!;
	private SimulationModeTransitionView _simulationTransition = null!;
	private CellVolumeMeshStore _cellVolumeMeshes = null!;
	private Controller _camera = null!;
	private HazardProximityOverlay _hazardProximityOverlay = null!;
	private BattleCameraDirector _cameraDirector = null!;
	private OrbitPose? _preTutorialMovePose;
	private MoveGhostView _moveGhost = null!;
	private MoveRouteRibbonView _moveRouteRibbon = null!;
	private MoveCandidateOutlineView _moveCandidateOutlines = null!;
	private TargetOpportunityOverlay _targetOpportunityOverlay = null!;
	private CanvasLayer _targetOpportunityLayer = null!;
	private RelationshipGuideView _targetingGuide = null!;
	private Node3D _movementAfterimages = null!;
	private readonly List<MovementAfterimageView> _movementPathViews = [];
	private MovementAfterimageView _abilityOrigins = null!;
	private UnitDisplayState? _abilityAimResult;

	private PresentationFrame _currentFrame = null!;
	private int _presentedPlanningActionCount;

	private bool _strategicBattle;
	private IReadOnlyList<BattleSpawn> _encounterSpawns = [];
	private readonly Dictionary<string, Pilot> _encounterPilots = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> _playerPilotPortraitIdsByShipId = new(StringComparer.Ordinal);
	private PilotSpeechHost _pilotSpeech = null!;
	private readonly Dictionary<string, string> _pilotShipIds = new(StringComparer.Ordinal);
	private bool _exiting;
	private int _xpDifficulty = BattleEncounter.DefaultXpDifficulty;
	private EBattlePhase _lastPhase = EBattlePhase.Preloaded;
	private readonly List<IReadOnlyList<string>> _completedTurnOrders = [];
	private readonly List<string> _resolvedRoundActivations = [];
	private readonly Dictionary<string, EType> _unitTypes = new(StringComparer.Ordinal);
	private IReadOnlyList<string> _currentTurnActivations = [];
	private IReadOnlyList<TurnFlowEntry> _turnFlowTimeline = [];
	private GradientTexture2D? _enemyTurnFlowHalo;
	private bool _replayCompletesRound;
	private bool _simulationVisualsEnabled;
	private bool _requestedSimulationVisuals;
	private bool _openingVisualTransitionPending = true;
	private bool _firstPlayerEntryPending = true;
	private bool _firstPlayerCameraMoveStarted;
	private bool _tutorialSideViewApplied;
	private bool _animateTurnFlowForPhaseTransition;
	private int _simulationTransitionRound;
	private int _fullReplayTransitionsThisRound;
	public BattleEncounter? DevEncounter { get; set; }
	private bool AcceptsCommands =>
		!_openingVisualTransitionPending && !_firstPlayerEntryPending
		&& _battle.AcceptsPlayerInput && !_frames.IsInspecting(_battle);
	private bool CanEndTurn =>
		ShouldAllowEndTurn(
			AcceptsCommands,
			_battleTutorial is not null
			&& Session.Instance.Run.Tutorials?.IsActive == true
			&& !_battleTutorial.AllowsEndTurn);

	public override void _Ready()
	{
		_strategicBattle = DevEncounter is null && Session.Instance.Run.ActiveBattle is not null;
		int backdropSeed;
		if (_strategicBattle)
		{
			try
			{
				_encounterSpawns = Session.Instance.Run.ActiveBattle!.Spawns;
				_xpDifficulty = Session.Instance.Run.ActiveBattle!.XpDifficulty;
				_battle = Session.Instance.Run.CreateActiveBattleOrchestrator(start: false);
				backdropSeed = Session.Instance.Run.ActiveBattle!.Seed;
			}
			catch (InvalidOperationException)
			{
				Session.Instance.Run.AbandonUnplayableActiveBattle();
				Callable.From(() =>
					Session.Instance.ChangeSceneToFile(MapNavigationContext.MapScenePath)).CallDeferred();
				return;
			}
		}
		else
		{
			var seed = Random.Shared.Next();
			var devEncounter = DevEncounter ?? BattleEncounter.DevDefault(seed, asteroidTerrain: true, reinforcements: true);
			foreach (var pilot in devEncounter.DevPilots)
				_encounterPilots[pilot.Id] = pilot;

			_encounterSpawns = devEncounter.Spawns;
			_xpDifficulty = devEncounter.XpDifficulty;
			_battle = BattleOrchestrator.PrepareFromEncounter(devEncounter);
			backdropSeed = devEncounter.Seed;
		}
		foreach (var spawn in _encounterSpawns)
		{
			if (spawn.PilotId is { } pilotId
				&& Session.Instance.Run.PilotRegistry.TryGet(pilotId, out var pilot))
				_encounterPilots[pilotId] = pilot;
		}

		Session.Instance.RegisterAutosaveContext(
			() => _battle.Engine.World,
			() => new SaveGateState(
				HasActiveRun: true,
				StrategicWaitingForPlayerInput: false,
				StrategicResolvingAction: false,
				StrategicHasUncommittedPlayerBatch: false,
				BattleResolving: _battle.Phase == EBattlePhase.Resolving,
				BattleReplaying: _battle.Phase == EBattlePhase.Replaying,
				SceneTransitioning: false));
		Session.Instance.DevMenu.SetBattleActions(
			() => _battle.CanForceOutcome,
			() => ForceOutcome(EBattleResult.Win),
			() => ForceOutcome(EBattleResult.Lose));
		_agent = _battle.PlayerAgent;
		_frames = new PresentationFrameBuilder();
		var layout = _battle.Layout;

		_camera = GetNode<Controller>("Camera3D");
		_cameraDirector = new BattleCameraDirector(_camera);
		_camera.ManualInputStarted += _cameraDirector.OnManualInputStarted;
		_cellVolumeMeshes = new CellVolumeMeshStore();
		_gridView = GetNode<GridView>("GridView");
		_gridView.Build(_camera, _cellVolumeMeshes);
		_gridView.Visible = false;

		_areaActionPreview = new AreaActionPreviewView { Name = "AreaActionPreview" };
		_areaActionPreview.Build(_cellVolumeMeshes);
		AddChild(_areaActionPreview);

		_voidBombPreview = new VoidBombPreviewView { Name = "VoidBombPreview" };
		_voidBombPreview.Build(_cellVolumeMeshes);
		AddChild(_voidBombPreview);

		_abilitySourcePicker = new AbilitySourcePickerView { Name = "AbilitySourcePicker" };
		_abilitySourcePicker.Configure(_camera);
		AddChild(_abilitySourcePicker);

		var gridCenter = WorldMapping.GridCenter(layout.Grid);
		var openingStates = _battle.PendingReplay?.StartStates;
		var playerPositions = new List<Vector3>();
		foreach (var unit in UnitRegistry.For(_battle.Engine.World).All)
		{
			if (unit.Team != ETeam.Player)
				continue;

			var state = openingStates is null ? unit.State : openingStates.GetValueOrDefault(unit.State.Id);
			if (state is { IsAlive: true })
				playerPositions.Add(WorldMapping.ToWorld(state.Position));
		}
		var viewportSize = GetViewport().GetVisibleRect().Size;
		var leadState = openingStates is null
			? _battle.Engine.World.StateOf(_battle.PlayerId)
			: openingStates[_battle.PlayerId];
		var openingPose = BattleCameraPoses.PlayerTeamOpening(
			leadState, playerPositions,
			_camera.Fov, viewportSize.X / viewportSize.Y);
		_camera.SetFocus(
			openingPose.Pivot,
			openingPose.Distance,
			openingPose.Yaw,
			openingPose.Pitch);
		_simulationBackdrop = new SimulationBackdropView { Name = "BattleBackdrop" };
		AddChild(_simulationBackdrop);
		_simulationBackdrop.Build(
			layout.Grid, backdropSeed, _camera,
			decorativeAsteroids: true);
		var chamberRadius = layout.Grid.Width * WorldMapping.CellSize * 0.5f;
		RedDwarfSun.Configure(
			GetNode<DirectionalLight3D>("DirectionalLight3D"),
			gridCenter,
			chamberRadius);

		var hazardsRoot = new Node3D { Name = "WorldHazards" };
		AddChild(hazardsRoot);
		_gravityWellsView = new GravityWellsView { Name = "GravityWells" };
		_gravityWellsView.Configure(_camera);
		hazardsRoot.AddChild(_gravityWellsView);
		_asteroidView = new BoardAsteroidView();
		_asteroidView.Build(_camera, layout.Asteroids);
		hazardsRoot.AddChild(_asteroidView);
		_camera.OverviewOcclusion = _asteroidView.CountOccludedTargets;
		var cryoPlumeView = new CryoPlumeView { Name = "CryoPlumes", EncounterSeed = backdropSeed };
		cryoPlumeView.Build(_battle.Engine.World.NonUnits.Values.OfType<CryoPlume>());
		hazardsRoot.AddChild(cryoPlumeView);
		_ionStormView = new CryoPlumeView { Name = "IonStorms", EncounterSeed = backdropSeed };
		hazardsRoot.AddChild(_ionStormView);
		_goopHazardView = new GoopHazardView { Name = "GoopHazards" };
		hazardsRoot.AddChild(_goopHazardView);
		_asteroidBeltsView = new AsteroidBeltsView { Name = "AsteroidBelts", EncounterSeed = backdropSeed };
		hazardsRoot.AddChild(_asteroidBeltsView);
		SyncAuthoritativeHazardViews();

		_unitsRoot = GetNode<Node3D>("Units");
		_battleView = new BattleView { Name = "BattleView" };
		_unitsRoot.AddChild(_battleView);
		_battleView.ShieldTintForActor = actorId => ShieldFaceMaterials.TeamTint(TeamForActor(actorId));
		_battleView.BindInitial(layout.Participants.Select(pair =>
			(pair.Key, _battle.Engine.World.StateOf(pair.Key), ColorFor(pair.Value))));
		_simulationPresentation = new SimulationModePresentation(
			_simulationBackdrop.TintMaterial,
			_simulationBackdrop.WorldEnvironment,
			_asteroidView.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>(),
			new[] { "MovementRangeShell", "MovementLocalGrid", "MovementCentralOutline" }
				.Select(name => (StandardMaterial3D)_gridView.GetNode<MeshInstance3D>(name).MaterialOverride));
		_enemyRangeTether = new EnemyRangeTetherView
		{
			Name = "EnemyRangeTether",
			ShowRangeGuides = false,
		};
		_enemyRangeTether.Configure(layout.Grid);
		_unitsRoot.AddChild(_enemyRangeTether);
		_targetingGuide = new RelationshipGuideView
		{
			Name = "TargetingGuide",
			ShowReticle = false,
			AnimateAlignment = true,
		};
		_unitsRoot.AddChild(_targetingGuide);
		_pickedTargetMarks = new PickedTargetMarksView { Name = "PickedTargetMarks" };
		_unitsRoot.AddChild(_pickedTargetMarks);
		_moveGhost = new MoveGhostView
		{
			Name = "MoveGhost",
			ShowAxisGuides = false,
		};
		_moveGhost.Configure(_camera);
		_unitsRoot.AddChild(_moveGhost);
		_moveRouteRibbon = new MoveRouteRibbonView { Name = "MoveRouteRibbon" };
		_unitsRoot.AddChild(_moveRouteRibbon);
		_moveCandidateOutlines = new MoveCandidateOutlineView { Name = "MoveCandidateOutlines" };
		_unitsRoot.AddChild(_moveCandidateOutlines);
		_movementAfterimages = new Node3D { Name = "MovementAfterimages" };
		_unitsRoot.AddChild(_movementAfterimages);
		_abilityOrigins = new MovementAfterimageView { Name = "AbilityOrigins" };
		_unitsRoot.AddChild(_abilityOrigins);

		_targetOpportunityLayer = new CanvasLayer
		{
			Name = "TargetOpportunityLayer",
			Layer = 20,
		};
		_targetOpportunityOverlay = new TargetOpportunityOverlay { Name = "TargetOpportunityOverlay" };
		_targetOpportunityOverlay.Configure(_camera);
		_targetOpportunityLayer.AddChild(_targetOpportunityOverlay);
		AddChild(_targetOpportunityLayer);

		var hazardLayer = new CanvasLayer
		{
			Name = "HazardProximityLayer",
			Layer = 4,
		};
		_hazardProximityOverlay = new HazardProximityOverlay
		{
			Name = "HazardProximityOverlay",
			Visible = false,
		};
		hazardLayer.AddChild(_hazardProximityOverlay);
		AddChild(hazardLayer);

		_battleHud = new BattleHud { Name = "BattleHud" };
		_battleHud.Build();
		_camera.CameraObstructions = _battleHud.VisibleCameraObstructions;
		_hazardProximityOverlay.Configure(_camera, _battleHud);
		_battleHud.SetStrategicBattle(_strategicBattle);
		_battleHud.TurnFlowBar.SetPortraitResolver(PortraitForUnit);
		_battleHud.TurnFlowBar.SetPortraitTintResolver(PortraitTintForUnit);
		_battleHud.TurnFlowBar.SetUnitVisualResolver(TurnFlowVisualForUnit);
		AddChild(_battleHud);
		_pilotSpeech = new PilotSpeechHost(ResolvePilotSpeechAnchor, 12);
		AddChild(_pilotSpeech);
		foreach (var spawn in _encounterSpawns)
		{
			if (spawn.Team != ETeam.Player)
				continue;

			_playerPilotPortraitIdsByShipId[spawn.Ship.Id] =
				spawn.Pilot?.PortraitId ?? PilotPortraitId.Default;
			if (spawn.PilotId is not { } pilotId)
				continue;

			_pilotShipIds.Add(pilotId, spawn.Ship.Id);
			PilotPersonality? personality = _encounterPilots.TryGetValue(pilotId, out var pilot)
				&& !Session.Instance.Run.PilotRegistry.TryGet(pilotId, out _)
				? pilot.EffectivePersonality
				: null;
			Session.Instance.Run.Barks.RegisterPilot(
				pilotId, line => _pilotSpeech.Say(pilotId, line), personality);
		}

		_translator = new UserIntentTranslator(
			_battle.PlayerId,
			_agent,
			_camera,
			_battleHud,
			_moveGhost.RollButton,
			_abilitySourcePicker,
			_battleView.UnitViews)
		{
			Name = "UserIntentTranslator",
		};
		AddChild(_translator);
		_camera.ManualInputStarted += _translator.OnCameraManualInputStarted;
		WireTranslator();
		WireHudToTranslator();

		_replayPlayer = new TurnReplayPlayer { Name = "TurnReplayPlayer" };
		_replayPlayer.Configure(
			_battleView.UnitViews,
			ColorForActor,
			(state, color) => _battleView.Ensure(state, color),
			_battleView.Remove,
			states => _battleView.ApplyUnitStates(states, ColorForActor),
			ApplyReplayState,
			_goopHazardView.Show,
			_goopHazardView.Remove,
			PlayImpactReaction,
			_asteroidBeltsView.ApplyChange);
		_replayPlayer.TurnFlowIndexChanged += OnTurnFlowIndexChanged;
		_replayPlayer.TurnFlowHandoffRequested = OnTurnFlowHandoffRequested;
		var fastReplay = GameSettings.ReadBattleReplayFastForward();
		_replayPlayer.PlaybackSpeed = fastReplay ? 1 : 0.5;
		_battleHud.SetReplayFastForward(fastReplay);
		_battleHud.ReplaySpeedSelected += OnReplaySpeedSelected;
		_replayPlayer.PlaybackStarted += () => _battleHud.SetReplayControlsVisible(true);
		_replayPlayer.PlaybackComplete += () => _battleHud.SetReplayControlsVisible(false);
		AddChild(_replayPlayer);

		_simulationTransition = new SimulationModeTransitionView
		{
			Name = "SimulationModeTransition",
			SnapshotExclusion = () => _battleHud.TurnFlowTransitionRect,
		};
		_simulationTransition.TransitionStateChanged += _battleHud.SetTurnFlowTransitionActive;
		_simulationTransition.TransitionStateChanged += OnSimulationTransitionChanged;
		_simulationTransition.VisualStarted += AnimateTurnFlowForPhaseTransition;
		AddChild(_simulationTransition);
		_replayDirector = new ReplayDirector { Name = "ReplayDirector" };
		_replayDirector.Configure(
			_battle,
			_replayPlayer,
			_battleView,
			_cameraDirector,
			ColorForActor,
			() => !_openingVisualTransitionPending
				&& !_simulationTransition.IsTransitioning && !_battleHud.TurnFlowBar.IsAnimating,
			_asteroidBeltsView.Apply);
		AddChild(_replayDirector);

		_agent.PlanningChanged += OnPlanningChanged;
		_battle.PhaseChanged += OnPhaseChanged;
		_battle.TurnResolved += OnTurnResolved;

		_camera.ManualInputSuppressed = true;
		_cameraDirector.EnterManual();
		if (_battle.Phase == EBattlePhase.Replaying && _battle.PendingReplay is { } openingReplay)
			OnTurnResolved(openingReplay, _battle.PendingReplayTurn);
		else if (_battle.Phase == EBattlePhase.PlayerTurn)
			SyncAuthoritativeUnitViewsFromWorld();
		_requestedSimulationVisuals = false;
		RefreshPresentation();
		ApplySimulationVisuals(false);
		_lastPhase = _battle.Phase;
		FinishOpening();
	}

	private async void FinishOpening()
	{
		var session = Session.Instance;
		var needsStart = _battle.Phase == EBattlePhase.Preloaded;
		if (needsStart)
			session.HoldSceneFade();
		try
		{
			if (needsStart)
				await _battle.StartAsync("battle scene");

			if (_exiting || !IsInsideTree())
				return;

			_replayDirector.ShowOpeningReplay();
			GetTree().CreateTimer(OpeningCameraHoldSeconds).Timeout += OnOpeningHoldElapsed;
		}
		catch (InvalidOperationException ex)
		{
			GD.PushError($"Battle opening failed: {ex}");
			if (!_exiting)
			{
				_openingVisualTransitionPending = false;
				_camera.ManualInputSuppressed = false;
			}
		}
		finally
		{
			if (needsStart)
				session.ReleaseSceneFade();
		}
	}

	private void OnOpeningHoldElapsed()
	{
		if (!IsInsideTree() || _exiting)
			return;

		_openingVisualTransitionPending = false;
		if (_battle.Phase == EBattlePhase.PlayerTurn)
			BeginFirstPlayerEntry();
		else
		{
			_camera.ManualInputSuppressed = false;
			TransitionSimulationVisualsForPhase(_battle.Phase, battleOpening: true);
		}
	}

	private void BeginFirstPlayerEntry()
	{
		if (_firstPlayerCameraMoveStarted)
			return;
		_firstPlayerCameraMoveStarted = true;
		var pose = BattleCameraPoses.PlayerRetro(_battle.Engine.World.StateOf(_battle.ActivePlayerId));
		pose.Distance = ActivePlayerFocusDistance;
		_cameraDirector.BeginFirstPlayerTurn(pose);
	}

	private void OnSimulationTransitionChanged(bool transitioning)
	{
		if (_exiting || !IsInsideTree() || _battle.Phase != EBattlePhase.PlayerTurn
			|| transitioning || !_firstPlayerEntryPending || !_firstPlayerCameraMoveStarted
			|| !_simulationVisualsEnabled)
			return;
		_firstPlayerEntryPending = false;
		ConfigureTutorial();
		RefreshPresentation();
	}

	private void ConfigureTutorial()
	{
		if (!IsInsideTree() || DevEncounter is not null)
			return;

		var run = Session.Instance.Run;
		if (run.Tutorials is null && !GameSettings.ReadShowTutorials())
			return;
		if (run.Tutorials is null)
			run.ConfigureTutorials(true);
		if (run.Tutorials is not { } tutorials)
			return;

		var worldIndicators = new BattleWorldIndicators { Name = "BattleWorldIndicators" };
		worldIndicators.Configure(_battle.Layout, _battleView);
		AddChild(worldIndicators);

		var host = Session.Instance.TutorialDialogHost;
		host.ApplyBattleLayout();
		_battleTutorial = new BattleTutorialAdapter(
			tutorials,
			_battle,
			CreatePosedUnitGhost("TutorialGhost"));
		_battleTutorial.MoveSelectionCancellationRequested += _translator.OnUndo;
		tutorials.FlowCompleted += OnTutorialFlowCompleted;
		tutorials.StepPresented += OnTutorialStepPresented;
		_battleTutorial.Attach(
			host.Dialog,
			Session.Instance.HintDialogHost,
			new BattleWorldFocus(
				_camera,
				_battle.Layout,
				_battleView,
				() => _agent.Sim.StateOf<ActorState>(_battle.PlayerId)),
			worldIndicators);
		RefreshPresentation();
	}

	public PosedUnitGhostView CreatePosedUnitGhost(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		var ghost = new PosedUnitGhostView { Name = name };
		_unitsRoot.AddChild(ghost);
		return ghost;
	}

	public override void _Process(double delta)
	{
		_simulationBackdrop?.SyncCamera(_camera);
		if (_cellVolumeMeshes is null || _currentFrame is null)
			return;

		if (_cameraDirector.NeedsTick)
			_cameraDirector.Tick((float)delta, GetPlayerRenderedPosition());
		if (_translator.IsMovePoseLocked && _currentFrame.MoveDestination is { } destination)
			_battleTutorial?.PositionMoveHint(MoveHintPosition(destination, _currentFrame.ReachableMoveHeadings));
		if (_battle.Phase == EBattlePhase.PlayerTurn && _firstPlayerCameraMoveStarted
			&& _firstPlayerEntryPending && !_cameraDirector.IsOpeningPlayerFocusMoving
			&& !_requestedSimulationVisuals)
		{
			_camera.ManualInputSuppressed = false;
			_requestedSimulationVisuals = true;
			_simulationTransition.Transition(() => ApplySimulationVisuals(true));
		}

		if (_currentFrame.AbilityChoices.Count > 1)
			ApplyMountSelector(_currentFrame);
		UpdateAsteroidOcclusionTargets(_currentFrame);
		var meshUpdates = _cellVolumeMeshes.Pump(_currentFrame.SimulationTick);
		foreach (var failure in meshUpdates.Failures)
			GD.PushError($"Cell-volume mesh generation failed for {failure.Key}: {failure.Error}");
		if (meshUpdates.ProcessedCount > 0)
			ApplyFrame(_currentFrame);
	}

	private void WireHudToTranslator()
	{
		_battleHud.TurnFlowBar.UnitClicked += FocusUnitFromTopBar;
		_battleHud.CommandHud.AbilityModeRequested += OnAbilityModeRequested;
		_battleHud.MountFaceHovered += _translator.OnMountFaceHovered;
		_battleHud.CommandHud.ExecuteRequested += _translator.OnEndTurn;
		_battleHud.CommandHud.UndoRequested += _translator.OnUndo;
		_battleHud.CommandHud.FocusRequested += _translator.OnFocusCamera;
		_battleHud.CommandHud.CycleTargetRequested += CycleEnemyFocus;
		_battleHud.CommandHud.ReturnToPlayerRequested += _translator.OnReturnToPlayer;
		_battleHud.VictoryOverlay.ContinueRequested += OnScorecardContinue;
		_battleHud.VictoryOverlay.ScrapRequested += OnOutcomeScrapRequested;
		_battleHud.RestartRequested += _translator.OnRestart;
		_battleHud.RetireRequested += _translator.OnRetire;
		_battleHud.MainMenuRequested += GoToMainMenu;
		_battleHud.PauseMenu.SaveRequested += SaveGame;
	}

	private void SaveGame()
	{
		if (_battle.Phase != EBattlePhase.PlayerTurn || _replayPlayer.IsPlaying)
		{
			_battleHud.PauseMenu.ShowSaveFailure();
			GD.PrintErr("Failed to save game: battle is not ready for player input.");
			return;
		}

		var result = Session.Instance.TrySaveBeforeLeavingRun(_battle.Engine.World);
		if (result == GrimSpace.Run.Persistence.SaveStorageResult.Success)
			_battleHud.PauseMenu.ShowSaveConfirmation();
		else
		{
			_battleHud.PauseMenu.ShowSaveFailure();
			GD.PrintErr($"Failed to save game: {result}");
		}
	}

	private void WireTranslator()
	{
		var moveConfirmationSounds = Enumerable.Range(1, 8)
			.Select(index =>
			{
				var path = $"res://assets/sfx/ui/simulation_move_confirm_0{index}.wav";
				return GD.Load<AudioStream>(path)
					?? throw new InvalidOperationException($"Could not load movement confirmation SFX '{path}'.");
			})
			.ToArray();
		var moveConfirmationSound = new AudioStreamPlayer { Bus = AudioBuses.Sfx };
		AddChild(moveConfirmationSound);

		var weaponConfirmationSounds = Enumerable.Range(1, 4)
			.Select(index =>
			{
				var path = $"res://assets/sfx/ui/simulation_weapon_confirm_0{index}.wav";
				return GD.Load<AudioStream>(path)
					?? throw new InvalidOperationException($"Could not load weapon confirmation SFX '{path}'.");
			})
			.ToArray();
		var weaponConfirmationSound = new AudioStreamPlayer { Bus = AudioBuses.Sfx };
		AddChild(weaponConfirmationSound);

		_translator.ModeRequested += OnModeRequested;
		_translator.MoveHoverChanged += OnMoveHoverChanged;
		_translator.MoveIsolationRequested += candidates =>
		{
			if (candidates is null)
				_frames.Interaction.ReleaseMoveIsolation();
			else
				_frames.Interaction.IsolateMoveCells(candidates);
			RefreshPresentation();
		};
		_translator.MoveSelectionStarted += OnMoveSelectionStarted;
		_translator.MoveReopenRequested += OnMoveReopenRequested;
		_translator.MovePoseRequested += basis =>
		{
			_frames.Interaction.SetMovePose(basis);
			_battleTutorial?.NotifyMovePoseChanged(basis);
			RefreshPresentation();
		};
		_translator.MoveSelectionCanceled += () =>
		{
			_frames.Interaction.ClearMoveSelection();
			_battleTutorial?.NotifyMoveSelectionCanceled();
			EndTutorialMoveFocus(completed: false);
			RefreshPresentation();
		};
		_translator.HeadingPickAttentionRequested += () =>
			_moveGhost.NudgeHeadingAttention();
		_translator.RequiredMovePoseAttentionRequested += mismatch =>
		{
			_battleTutorial?.NotifyMovePoseMismatch(mismatch);
			if (mismatch == MovePose.Mismatch.Roll)
				_moveGhost.NudgeRollAttention();
			else
				_moveGhost.NudgeHeadingAttention();
		};
		_translator.MoveSelectionCompleted += () =>
		{
			_frames.Interaction.CompleteMoveSelection();
			_battleTutorial?.NotifyMoveSelectionCompleted();
			EndTutorialMoveFocus(completed: true);
			moveConfirmationSound.Stream = moveConfirmationSounds[Random.Shared.Next(moveConfirmationSounds.Length)];
			moveConfirmationSound.Play();
			RefreshPresentation();
		};
		_translator.AbilityHoverChanged += OnAbilityHoverChanged;
		_translator.CycleEnemyRequested += CycleEnemyFocus;
		_translator.TargetCandidateRequested += OnTargetCandidateRequested;
		_translator.TargetPickConfirmRequested += OnTargetPickConfirmRequested;
		_translator.TargetPickUndoRequested += OnTargetPickUndoRequested;
		_translator.FacePickRequested += OnFacePickRequested;
		_translator.FacePickUndoRequested += OnFacePickUndoRequested;
		_translator.ReturnToPlayerRequested += ReturnToPlayer;
		_translator.FocusCameraRequested += FocusActivePlayer;
		_translator.UndoRequested += OnUndoRequested;
		_translator.UndoShortcutRequested += OnUndoShortcutRequested;
		_translator.EndTurnRequested += OnEndTurn;
		_translator.ActionFailed += OnActionFailed;
		_translator.AbilityConfirmed += choice =>
		{
			OnAbilityConfirmed(choice);
			if (choice.Action is LightningCannonAction or ScrapDroneSwarmAction or GoopGunAction
				or VoidBombAction or RamAction or HighVelocityRodAction or StingAction)
			{
				weaponConfirmationSound.Stream = weaponConfirmationSounds[Random.Shared.Next(weaponConfirmationSounds.Length)];
				weaponConfirmationSound.Play();
			}
		};
		_translator.RestartRequested += ResetBattle;
		_translator.RetireRequested += () => _battle.Retire();
	}

	private void OnPhaseChanged(EBattlePhase phase)
	{
		if (phase != EBattlePhase.PlayerTurn)
			_battleHud.TurnFlowBar.SetPlayerPlanning(false);
		var previous = _lastPhase;
		_lastPhase = phase;
		_animateTurnFlowForPhaseTransition =
			phase == EBattlePhase.PlayerTurn && previous == EBattlePhase.Replaying;
		if (phase == EBattlePhase.PlayerTurn)
		{
			BindActivePlayer();
			SyncAuthoritativeUnitViewsFromWorld();
			SyncAuthoritativeHazardViews();
		}
		if (phase == EBattlePhase.PlayerTurn && previous == EBattlePhase.Replaying)
		{
			CompleteReplayedRound();
			_currentTurnActivations = [];
		}

		RefreshPresentation();
		if (phase == EBattlePhase.PlayerTurn && _firstPlayerEntryPending && !_openingVisualTransitionPending)
			BeginFirstPlayerEntry();
		else
			TransitionSimulationVisualsForPhase(phase);
		if (phase == EBattlePhase.PlayerTurn && !_simulationTransition.IsTransitioning)
			AnimateTurnFlowForPhaseTransition();
		if (phase == EBattlePhase.PlayerTurn && !_openingVisualTransitionPending
			&& !_firstPlayerEntryPending && _battleTutorial is null)
			ConfigureTutorial();
		_battleTutorial?.NotifyBattlePhaseChanged(phase);
	}

	private void BindActivePlayer()
	{
		var activeAgent = _battle.PlayerAgent;
		if (ReferenceEquals(_agent, activeAgent))
			return;

		_agent.PlanningChanged -= OnPlanningChanged;
		_agent = activeAgent;
		_translator.Bind(_battle.ActivePlayerId, _agent);
		_agent.PlanningChanged += OnPlanningChanged;
		_presentedPlanningActionCount = _agent.Sim.Actions.Count;
		_frames.Interaction.ResetAfterTurn();
	}

	private void OnTurnResolved(TurnReplay replay, int completedTurn)
	{
		if (replay.IsReinforcementArrival)
			CompleteReplayedRound();

		foreach (var spawn in replay.History
			.OfType<Record<SpawnFacts>>()
			.Select(entry => entry.Value))
		{
			_unitTypes[spawn.SpawnedState.Id] = spawn.EntityType;
		}

		_resolvedRoundActivations.AddRange(replay.ActivationOrder);
		_replayCompletesRound = DidRoundComplete(completedTurn, _battle.TurnNumber);
		_currentTurnActivations = replay.ActivationOrder;
		RebuildTurnFlowTimeline();
		_frames.Interaction.ResetAfterTurn();
		_frames.AppendTurn(_battle, completedTurn, replay.History);
		RefreshPresentation();
	}

	private void CompleteReplayedRound()
	{
		if (_replayCompletesRound && _resolvedRoundActivations.Count > 0)
		{
			_completedTurnOrders.Add(_resolvedRoundActivations.ToArray());
			_resolvedRoundActivations.Clear();
		}
		_replayCompletesRound = false;
	}

	internal static bool DidRoundComplete(int resolvedTurn, int currentTurn) =>
		currentTurn > resolvedTurn;

	private void OnAbilityModeRequested(AbilityHudCatalog.Spec spec)
	{
		if (!AcceptsCommands)
			return;

		if (_translator.IsMovePoseLocked)
		{
			_translator.NudgeRequiredMovePose();
			return;
		}

		if (_frames.Interaction.ActiveAbilitySpec?.Mode == spec.Mode
			&& _currentFrame.TargetPick is { RequiresManualCommit: true, CanLockIn: true })
		{
			_translator.TryCommitTargetPick();
			return;
		}

		if (_frames.Interaction.ActiveAbilitySpec?.Mode == spec.Mode)
			return;

		_frames.Interaction.SetMode(spec.Mode, spec);
		RefreshPresentation();
		if (spec.TargetPick is null
			&& AbilityActivation.ImmediateChoice(_currentFrame.AbilityChoices) is { } immediate)
			_translator.OnAbilityChoiceSelected(immediate);
	}

	private void OnAbilityConfirmed(AbilityActivationChoice choice)
	{
		var position = WorldMapping.ToWorld(choice.Position);
		switch (choice.Action)
		{
			case LightningCannonAction:
				PresentationSfx.PlayWorldOneShot(
					this,
					position,
					PresentationSfx.LightningCannonMountChargePath);
				break;
			case ScrapDroneSwarmAction:
				PresentationSfx.PlayScrapDroneMount(this, position);
				break;
		}
	}

	private void OnModeRequested(EPlayerMode mode)
	{
		if (!AcceptsCommands)
			return;

		if (_translator.IsMovePoseLocked)
		{
			_translator.NudgeRequiredMovePose();
			return;
		}

		_frames.Interaction.SetMode(mode);
		RefreshPresentation();
	}

	private void OnMoveSelectionStarted(Coord destination, GridBasis basis)
	{
		_frames.Interaction.BeginMoveSelection(destination, basis);
		var requiredMove = _battleTutorial?.RequiredMoveBasis(destination) is not null;
		if (requiredMove)
		{
			_preTutorialMovePose = _camera.CurrentPose;
			_cameraDirector.EnterManual();
		}
		RefreshPresentation();
		_battleTutorial?.NotifyMoveSelectionStarted(
			destination, MoveHintPosition(destination, _currentFrame.ReachableMoveHeadings));
		if (requiredMove)
		{
			var pose = BattleCameraPoses.TutorialSide(
				_battle.Engine.World.StateOf(_battle.ActivePlayerId), ActivePlayerFocusDistance);
			_camera.TweenFocusOn(
				WorldMapping.ToWorld(destination),
				Mathf.Min(_camera.Distance, TutorialMoveFocusDistance),
				pose.Yaw,
				pose.Pitch);
		}
	}

	private Vector2 MoveHintPosition(Coord destination, IReadOnlyCollection<Coord> headings)
	{
		var world = WorldMapping.ToWorld(destination);
		var center = _camera.UnprojectPosition(world);
		var top = center.Y - 50f;
		foreach (var handle in MovementSelection.ProjectHeadingHandles(_camera, destination, headings))
			top = Mathf.Min(top, handle.Position.Y - ProjectedDirectionHandleRenderer.HitRadius);

		var cellWidth = center.DistanceTo(_camera.UnprojectPosition(
			world + _camera.GlobalBasis.X * WorldMapping.CellSize));
		top = Mathf.Min(top, center.Y - Mathf.Max(48f, cellWidth * 0.55f) - 16f);
		return new Vector2(center.X, top - 24f);
	}

	private void EndTutorialMoveFocus(bool completed)
	{
		if (_preTutorialMovePose is not { } pose)
			return;

		_preTutorialMovePose = null;
		var target = completed && GameSettings.BattleCameraRecenterAfterMovement
			? WorldMapping.ToWorld(_agent.Sim.StateOf<ActorState>(_battle.PlayerId).Position)
			: pose.Pivot;
		_camera.TweenFocusOn(target, pose.Distance, pose.Yaw, pose.Pitch);
	}

	private void OnMoveReopenRequested(Coord clickedCell)
	{
		var freshFrame = _frames.BuildFrame(_battle, _agent, AcceptsCommands);
		if (freshFrame.ReopenMoveCell != clickedCell)
			return;

		if (!TryUndo())
			return;

		var option = MovementSelection.ResolveOption(_currentFrame.MovePaths, clickedCell);
		if (option is null)
		{
			_frames.Interaction.ReportActionFailure();
			RefreshPresentation();
			return;
		}

		OnMoveSelectionStarted(option.EndPosition, option.EndBasis);
	}

	private void OnMoveHoverChanged(Coord? cell)
	{
		_frames.Interaction.SetMoveHover(cell, _currentFrame.MovePaths);
		RefreshPresentation();
	}

	private void OnEndTurn()
	{
		if (!CanEndTurn)
			return;

		_battle.EndTurn();
		RefreshPresentation();
	}

	private void OnUndoRequested()
	{
		TryUndo();
	}

	private void OnUndoShortcutRequested() => TryUndo();

	private bool TryUndo()
	{
		_frames.Interaction.ClearHovers();
		_frames.Interaction.ClearPoseHitOpportunities();
		var resetPlan = _battleTutorial?.ResetsPlanOnUndo == true;
		var undone = _agent.Undo();
		while (undone && resetPlan && _agent.CanUndo)
		{
			if (!_agent.Undo())
			{
				GD.PushWarning("Tutorial could not clear the remaining battle plan.");
				break;
			}
		}
		if (!undone)
			RefreshPresentation();
		return undone;
	}

	private void OnPlanningChanged()
	{
		var previousFrame = _currentFrame;
		var previousActionCount = _presentedPlanningActionCount;
		RefreshPresentation();

		var playerId = _battle.PlayerId;
		if (_battle.Phase != EBattlePhase.PlayerTurn || !_agent.IsPlanning
			|| previousFrame is null
			|| !previousFrame.PreviewUnits.TryGetValue(playerId, out var previousPlayer)
			|| !_currentFrame.PreviewUnits.TryGetValue(playerId, out var currentPlayer))
			return;

		_cameraDirector.OnPlanningChanged(
			WorldMapping.ToWorld(previousPlayer.Position),
			WorldMapping.ToWorld(currentPlayer.Position),
			previousActionCount,
			_presentedPlanningActionCount,
			GameSettings.BattleCameraRecenterAfterMovement);
	}

	private void RefreshPresentation()
	{
		var playerPlanning = _battle.Phase == EBattlePhase.PlayerTurn && !_replayPlayer.IsPlaying;
		_battleHud.TurnFlowBar.SetPlayerPlanning(playerPlanning);
		if (playerPlanning)
		{
			RebuildTurnFlowTimeline();
			var activeIndex = TurnFlowTimeline.IndexOfUnit(_turnFlowTimeline, _battle.ActivePlayerId);
			if (activeIndex >= 0 && !_animateTurnFlowForPhaseTransition && !_battleHud.TurnFlowBar.IsAnimating)
				_battleHud.SetTurnFlowIndex(activeIndex);
		}

		var frame = _frames.BuildFrame(_battle, _agent, AcceptsCommands);
		var previousFrame = _currentFrame;
		_currentFrame = frame;
		_presentedPlanningActionCount = _agent.Sim.Actions.Count;
		RefreshPlanningDisplacements(frame);
		_translator.SetPresentation(
			enabled: _battle.AcceptsPlayerInput && !_battle.IsBattleOver,
			canIssueActions: frame.CanAct,
			isInspecting: frame.IsInspecting,
			mode: frame.Mode,
			moveOptions: frame.MovePaths,
			hoveredMove: frame.HoveredMove,
			moveHoveredCell: _frames.Interaction.MoveHoveredCell,
			selectedMove: frame.SelectedMove,
			moveDestination: frame.MoveDestination,
			movePoseSelectionActive: frame.IsMovePoseSelectionActive,
			abilityChoices: frame.AbilityChoices,
			abilityHoveredIndex: frame.AbilityHoveredIndex,
			targetPick: frame.TargetPick,
			reopenMoveCell: frame.ReopenMoveCell,
			requiresFacePickAfterTargets:
				_frames.Interaction.ActiveAbilitySpec?.RequiresFacePickAfterTargets == true,
			facePickActive: frame.FacePickTargetId is not null,
			movementPickPreference: frame.MovementPickPreference,
			isolatedMoveCells: frame.IsolatedMoveCells,
			requiredMoveBasis: frame.IsMovePoseSelectionActive
				? _battleTutorial?.RequiredMoveBasis(frame.MoveDestination)
				: null);
		ApplyFrame(frame);
		if (frame.TargetingFocusId is { } targetId
			&& (previousFrame?.TargetingFocusId != targetId
				|| previousFrame.Mode != frame.Mode))
			_cameraDirector.FocusPlayer(GetUnitRenderedPosition(targetId));
	}

	private void OnActionFailed()
	{
		_frames.Interaction.ReportActionFailure();
		RefreshPresentation();
	}

	private void OnAbilityHoverChanged(int? index, int optionCount)
	{
		if (!AcceptsCommands || _frames.Interaction.AbilityHoveredIndex == index)
			return;

		_frames.Interaction.SetAbilityHover(index, optionCount);
		RefreshPresentation();
	}

	private void OnTargetCandidateRequested(string unitId)
	{
		_frames.Interaction.SetTargetCandidate(unitId);
		RefreshPresentation();
	}

	private void OnTargetPickConfirmRequested()
	{
		if (!_frames.Interaction.ConfirmTargetPick())
			return;

		RefreshPresentation();
		if (_currentFrame.TargetPick is { IsExactQuota: true, CanLockIn: true })
			_translator.TryCommitTargetPick();
	}

	private void OnTargetPickUndoRequested()
	{
		_frames.Interaction.UndoTargetPick();
		RefreshPresentation();
	}

	private void OnFacePickRequested(string targetId)
	{
		_frames.Interaction.BeginFacePick(targetId);
		RefreshPresentation();
	}

	private void OnFacePickUndoRequested()
	{
		if (_frames.Interaction.FacePickTargetId is not { } targetId)
			return;
		_frames.Interaction.UndoFacePickToTarget(targetId);
		RefreshPresentation();
	}

	private void CycleEnemyFocus()
	{
		if (!_battle.AcceptsPlayerInput)
			return;

		if (_currentFrame.TargetPick is { LegalIds.Count: > 0 } targetPick)
		{
			var index = targetPick.CandidateId is { } candidateId
				? targetPick.LegalIds.ToList().IndexOf(candidateId)
				: -1;
			_frames.Interaction.SetTargetCandidate(
				targetPick.LegalIds[(index + 1) % targetPick.LegalIds.Count]);
			RefreshPresentation();
			return;
		}

		var playerPosition = _currentFrame.MoveGhostState?.Position
			?? _currentFrame.PreviewUnits[_battle.PlayerId].Position;
		var enemies = _currentFrame.PreviewUnits
			.Where(pair =>
				PresentationFrameBuilder.IsBoardEnemy(
					_battle,
					_currentFrame.PreviewUnitTeams,
					pair.Key))
			.OrderBy(pair =>
			{
				var offset = pair.Value.Position - playerPosition;
				return offset.X * offset.X + offset.Y * offset.Y + offset.Z * offset.Z;
			})
			.ThenBy(pair => pair.Key, StringComparer.Ordinal)
			.Select(pair => pair.Key)
			.ToArray();
		if (enemies.Length == 0)
			return;

		var currentEnemyId = _frames.Interaction.RangeEnemyId
			?? _currentFrame.RangeEnemy?.EnemyId;
		var current = currentEnemyId is { } enemyId
			? Array.IndexOf(enemies, enemyId)
			: -1;
		_frames.Interaction.SetRangeEnemy(enemies[(current + 1) % enemies.Length]);
		RefreshPresentation();
	}

	private void FocusUnitFromTopBar(string unitId)
	{
		if (!TryApplyTopBarUnitFocus(unitId))
			return;

		if (unitId == _battle.ActivePlayerId)
			FocusActivePlayer();
		else
			_cameraDirector.FocusPlayer(GetUnitRenderedPosition(unitId));
	}

	private bool TryApplyTopBarUnitFocus(string unitId)
	{
		if (_translator.IsMovePoseLocked)
		{
			_translator.NudgeRequiredMovePose();
			return false;
		}

		if (_battle.Phase != EBattlePhase.Replaying && !_battle.AcceptsPlayerInput)
			return false;

		if (!TargetPickSpec.IsLiving(_battle.Engine.World, unitId))
			return false;

		_frames.Interaction.FocusUnit(unitId);
		RefreshPresentation();
		return true;
	}

	private void RebuildTurnFlowTimeline()
	{
		var upcoming = _replayCompletesRound && _battle.Phase == EBattlePhase.Replaying
			? []
			: CurrentTurnActivations();
		_turnFlowTimeline = TurnFlowTimeline.Build(
			_completedTurnOrders,
			_resolvedRoundActivations,
			upcoming);
		_battleHud.SetTurnFlowTimeline(_turnFlowTimeline);
	}

	private void OnTurnFlowIndexChanged(int indexInTurn)
	{
		var globalIndex = TurnFlowTimeline.StartOfReplaySegment(
			_turnFlowTimeline, _resolvedRoundActivations.Count, _currentTurnActivations.Count) + indexInTurn;
		_battleHud.SetTurnFlowIndex(globalIndex);
	}

	private void OnTurnFlowHandoffRequested(int indexInTurn, Action completed)
	{
		var globalIndex = TurnFlowTimeline.StartOfReplaySegment(
			_turnFlowTimeline, _resolvedRoundActivations.Count, _currentTurnActivations.Count) + indexInTurn;
		_battleHud.TurnFlowBar.AnimateHandoff(globalIndex, completed, _replayPlayer.CurrentPlaybackSpeed);
	}

	private void OnReplaySpeedSelected(bool fast)
	{
		_replayPlayer.PlaybackSpeed = fast ? 1 : 0.5;
		_battleHud.SetReplayFastForward(fast);
		var error = GameSettings.SaveBattleReplayFastForward(fast);
		if (error != Error.Ok)
			GD.PushError($"Could not save battle replay speed: {error}");
	}

	private void AnimateTurnFlowForPhaseTransition()
	{
		if (!_animateTurnFlowForPhaseTransition)
			return;

		_animateTurnFlowForPhaseTransition = false;
		var index = TurnFlowTimeline.IndexOfUnit(_turnFlowTimeline, _battle.ActivePlayerId);
		if (index >= 0 && index < _turnFlowTimeline.Count)
			_battleHud.TurnFlowBar.AnimateHandoff(index);
	}

	private IReadOnlyList<string> CurrentTurnActivations()
	{
		var registry = UnitRegistry.For(_battle.Engine.World);
		foreach (var unit in registry.All)
			_unitTypes[unit.State.Id] = unit.State.Type;

		return registry.ActivationOrder
			.Where(id => registry.TryGet(id, out var unit) && unit.State.IsAlive)
			.ToList();
	}

	private Texture2D? PortraitForUnit(string unitId)
	{
		if (_unitTypes.TryGetValue(unitId, out var knownType))
			return UnitPortraitCatalog.For(knownType);

		var registry = UnitRegistry.For(_battle.Engine.World);
		if (!registry.TryGet(unitId, out var unit))
			return null;

		_unitTypes[unitId] = unit.State.Type;
		return UnitPortraitCatalog.For(unit.State.Type);
	}

	private Color PortraitTintForUnit(string unitId)
	{
		var registry = UnitRegistry.For(_battle.Engine.World);
		if (!registry.TryGet(unitId, out var unit))
			return Colors.White;

		return ShipGearTierTint.ModulateFor(
			ShipLoadoutGearTier.FromLoadout(unit.State.Loadout, unit.State.Type));
	}

	private Control? TurnFlowVisualForUnit(string unitId)
	{
		if (TeamForActor(unitId) == ETeam.Enemy)
		{
			var icon = PortraitForUnit(unitId);
			if (icon is null)
				return null;

			return CreateEnemyTurnVisual(icon, PortraitTintForUnit(unitId), ref _enemyTurnFlowHalo);
		}

		if (!_playerPilotPortraitIdsByShipId.TryGetValue(unitId, out var portraitId))
			return null;

		var registry = UnitRegistry.For(_battle.Engine.World);
		if (!registry.TryGet(unitId, out var unit))
			return null;

		return CreatePilotTurnVisual(portraitId, unit.State.Type, PortraitTintForUnit(unitId));
	}

	internal static Control CreateEnemyTurnVisual(Texture2D icon, Color tint, ref GradientTexture2D? halo)
	{
			halo ??= new GradientTexture2D
			{
				Width = CenteredCarousel.SlotSize,
				Height = CenteredCarousel.SlotSize,
				Fill = GradientTexture2D.FillEnum.Radial,
				FillFrom = new Vector2(0.5f, 0.5f),
				FillTo = new Vector2(1f, 0.5f),
				Gradient = new Gradient
				{
					Offsets = [0f, 0.45f, 1f],
					Colors =
					[
						new Color(0.9f, 0.16f, 0.24f, 0.6f),
						new Color(0.8f, 0.1f, 0.19f, 0.35f),
						new Color(0.8f, 0.1f, 0.19f, 0f),
					],
				},
			};
			var enemyVisual = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			enemyVisual.AddChild(new TextureRect
			{
				Texture = halo,
				Position = Vector2.One * -6f,
				Size = Vector2.One * (CenteredCarousel.SlotSize + 12f),
				MouseFilter = Control.MouseFilterEnum.Ignore,
			});
			enemyVisual.AddChild(new TextureRect
			{
				Texture = icon,
				Modulate = tint,
				Position = Vector2.One * 6f,
				Size = Vector2.One * (CenteredCarousel.SlotSize - 12f),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore,
			});
			return enemyVisual;
	}

	internal static Control CreatePilotTurnVisual(string portraitId, EType type, Color shipTint)
	{
		const float portraitInset = 4f;
		const float portraitSize = CenteredCarousel.SlotSize - (portraitInset * 2f);
		const float badgeSize = 30f;
		const float reticleSize = CenteredCarousel.SlotSize;
		var visual = new Control
		{
			CustomMinimumSize = Vector2.One * reticleSize,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		visual.AddChild(new PilotPortrait(portraitId)
		{
			Position = Vector2.One * portraitInset,
			Size = Vector2.One * portraitSize,
		});
		var badge = new Control
		{
			Position = Vector2.One * (reticleSize - badgeSize),
			Size = Vector2.One * badgeSize,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		var shipIcon = UnitPortraitCatalog.For(type)
			?? throw new InvalidOperationException(
				$"Missing ship portrait for turn-flow unit type '{type}'.");
		var badgeBacking = new Panel
		{
			Position = Vector2.One * 7f,
			Size = Vector2.One * 16f,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		badgeBacking.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = HudPalettes.BlueCyan.DeepSurface,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
		});
		badge.AddChild(badgeBacking);
		badge.AddChild(new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			Texture = shipIcon,
			Modulate = shipTint,
			Position = Vector2.One * 5f,
			Size = Vector2.One * 20f,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		});
		badge.AddChild(new UiReticle(UiReticleVisual.Cyan)
		{
			SizeOverride = new UiSizeOverride(badgeSize, badgeSize),
			Size = Vector2.One * badgeSize,
		});
		visual.AddChild(badge);
		return visual;
	}

	private void ReturnToPlayer()
	{
		if (!_battle.AcceptsPlayerInput)
			return;

		if (_translator.IsMovePoseLocked)
		{
			_translator.NudgeRequiredMovePose();
			return;
		}

		_frames.Interaction.ClearFocus();
		RefreshPresentation();
		FocusActivePlayer();
	}

	private void FocusActivePlayer()
	{
		_cameraDirector.EnterManual();
		_camera.TweenFocusOn(GetPlayerRenderedPosition(), ActivePlayerFocusDistance);
	}

	private ETeam? TeamForActor(string actorId)
	{
		if (UnitRegistry.For(_battle.Engine.World).TryGet(actorId, out var unit))
			return unit.Team;

		if (_battle.Layout.Participants.TryGetValue(actorId, out var team))
			return team;

		if (_currentFrame is not null && _currentFrame.PreviewUnitTeams.TryGetValue(actorId, out var previewTeam))
			return previewTeam;

		return null;
	}

	private Color ColorForActor(string actorId) =>
		TeamForActor(actorId) is { } team ? ColorFor(team) : Colors.White;

	private void ApplyFrame(PresentationFrame frame)
	{
		_gravityWellsView.Apply(frame.GravityWells);
		_ionStormView.ApplyIonStorms(frame.IonStormCells);
		// Resolve mutates the live world before replay; replay owns cover until it completes.
		if (_battle.Phase is not (EBattlePhase.Resolving or EBattlePhase.Replaying))
			_asteroidBeltsView.Apply(frame.AsteroidBelts);
		if (ShouldApplyFrameUnitStates(_battle.Phase))
			ApplyUnitStates(frame);
		ApplyEnemyRangeTether(frame);
		_gridView.ApplyFrame(frame);
		_moveRouteRibbon.ApplyFrame(frame, _simulationVisualsEnabled);
		_moveCandidateOutlines.Apply(frame.IsolatedMoveCells,
			_simulationVisualsEnabled && frame.ShowMovePreview && !frame.ShowOutcomeOverlay);
		_moveGhost.Apply(
			frame.MoveGhostState,
			frame.MoveCheckpoints,
			frame.FocusState,
			frame.ReachableMoveHeadings,
			ColorForFrameActor(frame, frame.FocusId),
			selected: frame.SelectedMove is not null,
			requiredHeading: frame.IsMovePoseSelectionActive
				? _battleTutorial?.RequiredMoveBasis(frame.MoveDestination)?.Forward
				: null);
		var lethalTargets = frame.AbilityDamage
			.Where(entry => entry.Value.IsLethal)
			.Select(entry => new PoseHitOpportunity(
				entry.Key,
				TargetOpportunityOverlay.LethalIconPath,
				TargetOpportunityOverlay.LethalIconTint))
			.ToArray();
		_hazardProximityOverlay.Apply(
			frame.FocusState.Position,
			_battle.Engine.World.NonUnits.Values.OfType<Hazard>()
				.Where(hazard => hazard is not AsteroidBelt)
				.Concat(frame.AsteroidBelts));
		_targetOpportunityOverlay.Apply(
			frame.PreviewUnits,
			frame.PoseHitOpportunities.Concat(lethalTargets).ToArray());
		_abilitySourcePicker.Apply(
			frame.AbilityChoices.Count > 1 ? [] : frame.AbilityChoices,
			frame.AbilityHoveredIndex,
			showHoveredGhost: _abilityAimResult is null);
		_areaActionPreview.ApplyFrame(frame);
		_voidBombPreview.ApplyFrame(frame);
		_battleHud.Apply(
			frame,
			_battle.Phase,
			allowEndTurn: CanEndTurn,
			victorySummary: BuildVictorySummary(frame),
			highlights: _battleTutorial?.Highlights ?? default);
		if (_reinforcementWarning is null && frame.ReinforcementApproach.HasValue)
		{
			_reinforcementWarning = new ReinforcementWarningView { Name = "ReinforcementWarning" };
			AddChild(_reinforcementWarning);
			_reinforcementWarning.Build(_battleHud.ControlHints, _battleHud.TurnFlowBar);
		}
		_reinforcementWarning?.Apply(_battle.Layout.Grid, frame.ReinforcementApproach);
		ApplyMountSelector(frame);
		ReportIssueSystemContext.SetBattleSnapshot(
			$"Battle turn: {frame.TurnNumber}, sim tick: {frame.SimulationTick}, mode: {frame.Mode}");
		_simulationPresentation.Apply(
			_simulationVisualsEnabled,
			_battleView.UnitViews,
			frame.PreviewUnitTeams,
			_battle.PlayerId,
			frame.RangeEnemy?.EnemyId);
	}

	private void TransitionSimulationVisualsForPhase(EBattlePhase phase, bool battleOpening = false)
	{
		if (_openingVisualTransitionPending || phase == EBattlePhase.Resolving
			|| (phase == EBattlePhase.PlayerTurn && _firstPlayerEntryPending))
			return;

		var desired = ShouldUseSimulationVisuals(phase);
		if (desired == _requestedSimulationVisuals)
		{
			if (phase == EBattlePhase.Replaying && !_simulationVisualsEnabled)
				ApplySimulationVisuals(false);
			if (desired && !_simulationTransition.IsCapturing)
				_cameraDirector.CompleteReturnControl(GetPlayerRenderedPosition());
			return;
		}

		_requestedSimulationVisuals = desired;
		void ApplyMode()
		{
			ApplySimulationVisuals(desired);
			if (desired)
				_cameraDirector.CompleteReturnControl(GetPlayerRenderedPosition());
			else if (phase == EBattlePhase.Replaying)
				_replayDirector.ApplyReplayEntry();
		}
		if (desired == _simulationVisualsEnabled)
			_simulationTransition.ApplyImmediately(ApplyMode);
		else
		{
			var fast = phase == EBattlePhase.PlayerTurn && !battleOpening;
			if (phase == EBattlePhase.Replaying && !battleOpening)
			{
				var replay = _battle.PendingReplay
					?? throw new InvalidOperationException("Replay transition started without a pending replay.");
				var replayRound = _battle.PendingReplayTurn;
				if (_simulationTransitionRound != replayRound)
				{
					_simulationTransitionRound = replayRound;
					_fullReplayTransitionsThisRound = 0;
				}
				var participants = UnitRegistry.For(_battle.Engine.World).All
					.ToDictionary(unit => unit.State.Id, unit => unit.Team);
				var full = _cameraDirector.EnemyOverviewNeedsFullTransition
					|| ReplayActorPhase.ShouldUseFullTransition(
					replay.ActivationOrder, participants,
					DidRoundComplete(replayRound, _battle.TurnNumber),
					_fullReplayTransitionsThisRound);
				if (full)
					_fullReplayTransitionsThisRound++;
				fast = !full;
			}
			_simulationTransition.Transition(ApplyMode, fast: fast);
		}
	}

	private void ApplySimulationVisuals(bool enabled)
	{
		_simulationVisualsEnabled = enabled;
		_battleHud.SetSimulationVisualsEnabled(enabled);
		if (!enabled)
			_battleHud.HideMountSelector();
		_targetOpportunityLayer.Visible = enabled;
		_moveGhost.SetSimulationVisualsEnabled(enabled);
		_translator.SetMovementIsolationEnabled(enabled);
		_moveCandidateOutlines.Apply(_currentFrame.IsolatedMoveCells, enabled && _currentFrame.ShowMovePreview
			&& !_currentFrame.ShowOutcomeOverlay);
		_gridView.Visible = enabled;
		_moveRouteRibbon.ApplyFrame(_currentFrame, enabled);
		_hazardProximityOverlay.Visible = enabled;
		_gravityWellsView.SetSimulationEnabled(enabled);
		_simulationPresentation.Apply(
			enabled,
			_battleView.UnitViews,
			_currentFrame.PreviewUnitTeams,
			_battle.PlayerId,
			_currentFrame.RangeEnemy?.EnemyId);
		ApplyEnemyRangeTether(_currentFrame);
		if (enabled)
			ApplyMountSelector(_currentFrame);
	}

	private void ApplyMountSelector(PresentationFrame frame)
	{
		if (frame.AbilityChoices.Count <= 1)
		{
			_battleHud.HideMountSelector();
			return;
		}

		if (frame.AbilityChoices.Any(choice => choice.Orientation is null))
			throw new InvalidOperationException(
				"Multiple ability choices require spatial orientations.");

		var legalFaces = frame.AbilityChoices
			.Select(choice => choice.Orientation!.Value)
			.ToHashSet();
		var anchorState = frame.FacePickTargetId is { } facePickTargetId
			&& frame.PreviewUnits.TryGetValue(facePickTargetId, out var marked)
			? marked
			: frame.FocusState;
		var bodyFrame = anchorState.ToBodyFrame();
		var faceDirections = Enum.GetValues<ESpatialOrientation>()
			.ToDictionary(face => face, bodyFrame.Step);
		var handles = MovementSelection.ProjectHeadingHandles(
			_camera,
			anchorState.Position,
			faceDirections.Values.ToArray());
		if (handles.Count != faceDirections.Count)
		{
			_battleHud.HideMountSelector();
			return;
		}

		var handlesByDirection = handles.ToDictionary(handle => handle.Heading);
		var options = Enum.GetValues<ESpatialOrientation>()
			.Select(face =>
			{
				var handle = handlesByDirection[faceDirections[face]];
				return new MountFaceSelectorOption(
					face,
					HeadingDirectionColors.ForFace(face),
					legalFaces.Contains(face),
					handle.Position,
					handle.Rotation,
					handle.Kind);
			});
		var unitScreenPosition = _camera.UnprojectPosition(
			WorldMapping.ToWorld(anchorState.Position));
		_battleHud.ShowMountSelector(unitScreenPosition, options);
	}

	private void ApplyEnemyRangeTether(PresentationFrame frame)
	{
		ApplyTargetingGuide(frame);
		if (!_simulationVisualsEnabled)
		{
			_pickedTargetMarks.Apply([]);
			_enemyRangeTether.Apply(null, null, 0);
			return;
		}
		_pickedTargetMarks.Apply(
			(frame.TargetPick?.PickedIds ?? [])
				.Select(id => _battleView.UnitViews.GetValueOrDefault(id))
				.OfType<Node3D>()
				.ToArray());
		if (frame.RangeEnemy is not { } closest
			|| !_battleView.UnitViews.TryGetValue(_battle.PlayerId, out var player)
			|| !_battleView.UnitViews.TryGetValue(closest.EnemyId, out var enemy))
		{
			_enemyRangeTether.Apply(null, null, 0);
			return;
		}

		var sourceState = frame.MoveGhostState ?? frame.PreviewUnits[_battle.PlayerId];
		_enemyRangeTether.Apply(
			frame.MoveGhostState is null ? player : _moveGhost.GhostShip ?? player,
			enemy,
			closest.SeparationMeters,
			sourceState,
			frame.PreviewUnits[closest.EnemyId],
			pickHotkey: frame.TargetPick is { CanConfirmPick: true }
				? GameInputBindings.PrimaryLabel("battle_primary_click")
				: null,
			damage: frame.AbilityDamage.GetValueOrDefault(closest.EnemyId));
	}

	private void ApplyTargetingGuide(PresentationFrame frame)
	{
		if (!_simulationVisualsEnabled
			|| _battle.Phase is not (EBattlePhase.PlayerTurn or EBattlePhase.Resolving)
			|| frame.RangeEnemy is not { } target
			|| !frame.PreviewUnits.TryGetValue(target.EnemyId, out var targetState))
		{
			_targetingGuide.Visible = false;
			return;
		}

		var source = frame.MoveGhostState ?? _abilityAimResult ?? frame.FocusState;
		_targetingGuide.Visible = true;
		_targetingGuide.Apply(
			source.Position,
			targetState.Position,
			RelationshipGuideView.ReferencePlane.XZ,
			showAlignment: BattleDistance.SeparationMeters(
				(_abilityAimResult ?? frame.FocusState).Position,
				targetState.Position) < RelationshipGuideView.AlignmentDistanceMeters);
	}

	private void UpdateAsteroidOcclusionTargets(PresentationFrame frame)
	{
		var targets = new List<Vector3> { GetPlayerRenderedPosition() };
		if (_replayDirector.IsShowingReplay)
			targets.AddRange(_battleView.UnitViews.Values
				.Where(IsInstanceValid)
				.Select(view => view.GlobalPosition));

		if (frame.MoveGhostState is { } moveGhost)
			targets.Add(WorldMapping.ToWorld(moveGhost.Position));

		if (frame.HoveredAbilityChoice is { } ability)
			targets.Add(WorldMapping.ToWorld(ability.Position));

		foreach (var targetId in frame.ThreatenedUnitIds)
		{
			if (_battleView.UnitViews.TryGetValue(targetId, out var view))
				targets.Add(view.GlobalPosition);
			else if (frame.PreviewUnits.TryGetValue(targetId, out var state))
				targets.Add(WorldMapping.ToWorld(state.Position));
		}

		_asteroidView.SetOcclusionTargets(targets.Distinct().ToArray());
	}

	private void OnTutorialFlowCompleted(TutorialFlow _) => RefreshPresentation();

	private void OnTutorialStepPresented(TutorialFlow flow, TutorialStep step, bool _)
	{
		RefreshPresentation();
		if (_tutorialSideViewApplied || flow.Id != FirstBattleTutorial.Id
			|| step.TargetId != FirstBattleTutorial.ShieldApproachTargetId)
			return;

		_tutorialSideViewApplied = true;
		var pose = BattleCameraPoses.TutorialSide(
			_battle.Engine.World.StateOf(_battle.ActivePlayerId), ActivePlayerFocusDistance);
		_cameraDirector.EnterManual();
		_camera.TweenFocusOn(pose.Pivot, pose.Distance, pose.Yaw, pose.Pitch);
	}

	private void PlayImpactReaction(
		ImpactFacts impact, ETeam targetTeam, IReadOnlyList<string> livingShipIds, Action completed)
	{
		if (_exiting)
			return;

		var living = livingShipIds.ToHashSet(StringComparer.Ordinal);
		var pilotIds = _pilotShipIds
			.Where(pair => living.Contains(pair.Value))
			.Select(pair => pair.Key).ToArray();
		var barks = Session.Instance.Run.Barks;
		var decisions = targetTeam == ETeam.Enemy
			? barks.SelectEnemyKilled(impact, targetTeam, pilotIds)
			: impact.IsLethal
				? barks.SelectAllyDestroyed(impact, targetTeam, pilotIds)
				: barks.SelectPlayerHit(impact, targetTeam, pilotIds);
		var index = 0;
		void Next()
		{
			if (_exiting)
				return;
			while (index < decisions.Count)
			{
				var decision = decisions[index++];
				if (!_pilotShipIds.TryGetValue(decision.PilotId, out var shipId)
					|| !_battleView.UnitViews.TryGetValue(shipId, out var view)
					|| view.VisualState != UnitVisualState.Live)
					continue;

				_cameraDirector.BeginBark(view.GlobalPosition + Vector3.Up * 2f);
				GetTree().CreateTimer(BattleCameraDirector.BarkFocusTween).Timeout += () =>
				{
					if (_exiting)
						return;
					if (barks.Present(decision))
						_pilotSpeech.WhenIdle(Next);
					else
						Next();
				};
				return;
			}
			_cameraDirector.EndBark();
			completed();
		}

		if (decisions.Count == 0)
		{
			completed();
			return;
		}

		GetTree().CreateTimer(BattleCameraDirector.BarkSettleSeconds).Timeout += () =>
		{
			if (_exiting)
				return;
			_pilotSpeech.WhenIdle(Next);
		};
	}

	private PilotSpeechHost.Anchor? ResolvePilotSpeechAnchor(string pilotId)
	{
		if (!_pilotShipIds.TryGetValue(pilotId, out var shipId)
			|| !_battleView.UnitViews.TryGetValue(shipId, out var view)
			|| view.VisualState != UnitVisualState.Live
			|| !view.IsVisibleInTree())
			return null;

		var position = view.GlobalPosition + Vector3.Up * 2f;
		if (_camera.IsPositionBehind(position))
			return null;
		var screen = _camera.UnprojectPosition(position);
		if (!GetViewport().GetVisibleRect().HasPoint(screen))
			return null;

		var portraitId = Session.Instance.Run.PilotRegistry.TryGet(pilotId, out var pilot)
			? pilot.PortraitId
			: _encounterPilots.TryGetValue(pilotId, out var encounterPilot)
				? encounterPilot.PortraitId
				: _encounterSpawns.First(spawn => spawn.PilotId == pilotId).Pilot?.PortraitId
					?? throw new InvalidOperationException($"Missing portrait for speaking pilot '{pilotId}'.");
		return new PilotSpeechHost.Anchor(new Rect2(screen, Vector2.Zero), Above: true, PortraitId: portraitId);
	}

	private Vector3 GetPlayerRenderedPosition() =>
		GetUnitRenderedPosition(_battle.PlayerId);

	private Vector3 GetUnitRenderedPosition(string unitId)
	{
		if (_battleView.UnitViews.TryGetValue(unitId, out var view))
			return view.GlobalPosition;

		if (_currentFrame.PreviewUnits.TryGetValue(unitId, out var preview))
			return WorldMapping.ToWorld(preview.Position);

		return WorldMapping.ToWorld(_agent.Sim.StateOf<ActorState>(unitId).Position);
	}

	private void ApplyUnitStates(PresentationFrame frame)
	{
		var states = frame.PreviewUnits.ToDictionary(
			entry => entry.Key,
			entry => entry.Value.ToState());
		if (_abilityAimResult is { } aim)
			states[aim.Id] = aim.ToState();
		Color FrameColor(string actorId) => ColorForFrameActor(frame, actorId);
		if (UsesPlanningPreviewForFrameUnitStates(_battle.Phase))
			_battleView.ApplyPlanningPreview(states, FrameColor);
		else
			_battleView.ApplyUnitStates(states, FrameColor);
	}

	private void RefreshPlanningDisplacements(PresentationFrame frame)
	{
		if (_battle.Phase != EBattlePhase.PlayerTurn
			|| frame.IsInspecting
			|| frame.FocusId != _battle.ActivePlayerId)
		{
			_abilityAimResult = null;
			_abilityOrigins.ApplyOrigins([]);
			_movementAfterimages.Visible = false;
			foreach (var view in _movementPathViews)
				view.Visible = false;
			return;
		}

		var displacement = PlanningPreview.AbilityDisplacements(
			_agent.Sim,
			_battle.ActivePlayerId,
			frame.ShowWeaponPreviews ? frame.HoveredAbilityChoice?.Action : null);
		_abilityAimResult = displacement.AimResult;
		_abilityOrigins.ApplyOrigins(displacement.Origins);

		var paths = displacement.MovePaths.ToList();
		if (frame.SelectedMove is { } selectedMove)
			paths.Add(selectedMove.Checkpoints);
		while (_movementPathViews.Count < paths.Count)
		{
			var view = new MovementAfterimageView { Name = $"MovementPath{_movementPathViews.Count}" };
			_movementAfterimages.AddChild(view);
			_movementPathViews.Add(view);
		}
		for (var i = 0; i < _movementPathViews.Count; i++)
		{
			var active = i < paths.Count;
			_movementPathViews[i].Visible = active;
			if (active)
				_movementPathViews[i].Apply(paths[i], frame.FocusState);
		}
		_movementAfterimages.Visible = true;
	}

	private Color ColorForFrameActor(PresentationFrame frame, string actorId) =>
		frame.PreviewUnitTeams.TryGetValue(actorId, out var team)
			? ColorFor(team)
			: ColorForActor(actorId);

	private void SyncAuthoritativeUnitViewsFromWorld()
	{
		var states = UnitRegistry.For(_battle.Engine.World).All
			.Where(unit => unit.State.IsAlive)
			.ToDictionary(unit => unit.State.Id, unit => unit.State);
		_battleView.ApplyUnitStates(states, ColorForActor);
	}

	private void SyncAuthoritativeHazardViews()
	{
		_goopHazardView.Apply(
			_battle.Engine.World.NonUnits.Values.OfType<GoopHazard>());
	}

	private void ApplyReplayState(ActorState state)
	{
		if (_currentFrame.FocusState.Id == state.Id)
			_battleHud.CommandHud.ApplyDefenses(
				state.CurrentHullPoints,
				state.Loadout.BaseHullPoints,
				state.CurrentShieldPoints,
				state.Loadout.BaseShieldPoints,
				state.ShieldRegenerationPerTurn);
	}

	internal static bool ShouldApplyFrameUnitStates(EBattlePhase phase) =>
		phase != EBattlePhase.Replaying;

	internal static bool UsesPlanningPreviewForFrameUnitStates(EBattlePhase phase) =>
		ShouldUseSimulationVisuals(phase);

	internal static bool ShouldUseSimulationVisuals(EBattlePhase phase) =>
		phase is EBattlePhase.PlayerTurn or EBattlePhase.Resolving;

	internal static bool ShouldAllowEndTurn(bool acceptsCommands, bool tutorialBlocksEndTurn) =>
		acceptsCommands && !tutorialBlocksEndTurn;

	private BattleVictorySummary? BuildVictorySummary(PresentationFrame frame)
	{
		if (!frame.ShowOutcomeOverlay
			|| frame.Outcome is not (EBattleResult.Win or EBattleResult.Lose))
			return null;

		var outcome = CommitBattleOutcomeRules.CaptureOutcome(
			_battle.Engine.World,
			frame.Outcome);
		var run = Session.Instance.Run;
		var dropSettlement = frame.Outcome == EBattleResult.Win
			&& _strategicBattle
				? run.BattleDropSettlementFor(outcome.BattleId)
				: null;
		var summary = BattleVictorySummaryBuilder.Build(
			outcome,
			_encounterSpawns,
			_xpDifficulty,
			_frames.BattleTimelineEntries,
			pilotId => run.PilotRegistry.TryGet(pilotId, out var pilot)
				? pilot
				: _encounterPilots.GetValueOrDefault(pilotId),
			dropSettlement);
		if (dropSettlement is not null)
		{
			var stash = run.ItemInventory.StashCoresOwnedBy(RunState.PlayerFleetUnitId)
				.ToDictionary(core => core.Id, StringComparer.Ordinal);
			summary = summary with
			{
				Loot = new BattleVictoryLoot(
					dropSettlement.AwardedCores.Select(award => stash.GetValueOrDefault(award.Core.Id)).ToArray(),
					run.BattleLootResourcesFor(outcome.BattleId)),
			};
		}
		return summary;
	}

	private void OnOutcomeScrapRequested(string coreId)
	{
		var run = Session.Instance.Run;
		var intents = new StrategicIntentTranslator(RunState.PlayerFleetUnitId,
			run.StarSystem.ImmediatePlayerActions
				?? throw new InvalidOperationException("Battle loot requires immediate player actions."));
		var commands = new CoreInventoryCommands(run, intents, RefreshPresentation,
			(_, details) => _battleHud.VictoryOverlay.ShowScrapError(details));
		commands.TryScrapBattleLoot(_battle.Engine.World.BattleId, coreId);
	}

	private void OnScorecardContinue()
	{
		if (_strategicBattle)
			ReturnToStarMap();
		else
			ResetBattle();
	}

	private void ForceOutcome(EBattleResult result)
	{
		_battle.ForceOutcome(result);
	}

	private void ReturnToStarMap()
	{
		if (!_battle.IsBattleOver)
			return;

		if (!Session.Instance.Run.TryReturnFromBattle(_battle.Engine.World.BattleId))
			return;

		Session.Instance.ChangeSceneToFile("res://scenes/map.tscn");
	}

	private void ResetBattle()
	{
		Session.Instance.StartNewRun();
		Session.Instance.ReloadCurrentScene();
	}

	private void GoToMainMenu()
	{
		var result = Session.Instance.TrySaveBeforeLeavingRun(_battle.Engine.World);
		if (result != GrimSpace.Run.Persistence.SaveStorageResult.Success)
		{
			_battleHud.PauseMenu.ShowSaveFailure();
			GD.PrintErr($"Failed to save game before returning to main menu: {result}");
			return;
		}
		Session.Instance.ChangeSceneToFile("res://scenes/main.tscn");
	}

	private static Color ColorFor(ETeam team) =>
		team switch
		{
			ETeam.Player => new Color(0.25f, 0.85f, 0.35f),
			ETeam.Enemy => new Color(0.9f, 0.25f, 0.2f),
			_ => Colors.White,
		};

	public override void _ExitTree()
	{
		_exiting = true;
		_cameraDirector?.EndBark();
		_pilotSpeech?.Clear();
		foreach (var pilotId in _pilotShipIds.Keys)
			Session.Instance.Run.Barks.UnregisterPilot(pilotId);
		Session.Instance.ClearAutosaveContext();
		_camera.ManualInputStarted -= _cameraDirector.OnManualInputStarted;
		_camera.ManualInputStarted -= _translator.OnCameraManualInputStarted;
		_replayPlayer.TurnFlowIndexChanged -= OnTurnFlowIndexChanged;
		_agent.PlanningChanged -= OnPlanningChanged;
		_battle.PhaseChanged -= OnPhaseChanged;
		_battle.TurnResolved -= OnTurnResolved;
		if (Session.Instance.Run.Tutorials is { } tutorials)
		{
			tutorials.FlowCompleted -= OnTutorialFlowCompleted;
			tutorials.StepPresented -= OnTutorialStepPresented;
		}
		_battleTutorial?.Dispose();
		_battleTutorial = null;
		Session.Instance.DevMenu.ClearBattleActions();
		_simulationPresentation?.Dispose();
		_cellVolumeMeshes?.Dispose();
		_battle?.Dispose();
		ReportIssueSystemContext.SetBattleSnapshot(null);
		base._ExitTree();
	}
}
