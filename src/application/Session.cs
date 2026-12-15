using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using GrimSpace.Battle.World;
using Godot;
using GrimSpace.Core.Log;
using GrimSpace.Education;
using GrimSpace.Presentation;
using GrimSpace.Presentation.Dev;
using GrimSpace.Run;
using GrimSpace.Run.Persistence;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Application;

public partial class Session : Node
{
	public const double DefaultAutosaveIntervalSeconds = 60;

	private const string BattleScenePath = "res://scenes/battle.tscn";
	private const string MapScenePath = "res://scenes/map.tscn";
	private const float SceneFadeSeconds = 0.3f;

	private static Session? _instance;
	private AutosaveScheduler _autosaveScheduler = null!;
	private DevMenuOverlay _devMenu = null!;
	private Label _fpsLabel = null!;
	private ColorRect _sceneFade = null!;
	private SceneLoadingIndicator _sceneLoading = null!;
	private bool _beginningMapFromMenu;
	private bool _mapScenePreloadRequested;
	private bool _sceneTransitioning;
	private volatile bool _holdSceneFade;
	private PackedScene? _preloadedMapScene;
	private PackedScene? _battleScene;
	private TutorialDialogHost? _tutorialDialogHost;
	private HintDialogHost? _hintDialogHost;
	private readonly ISaveGameStorage _saveStorage;
	private readonly PersistenceRegistry _persistenceRegistry;
	private Func<BattleWorld?>? _autosaveBattleWorldProvider;
	private Func<SaveGateState>? _autosaveGateProvider;

	[Export(PropertyHint.Range, "5,3600,5")]
	public double AutosaveIntervalSeconds { get; set; } = DefaultAutosaveIntervalSeconds;

	public static Session Instance =>
		_instance ?? throw new InvalidOperationException("Session autoload is not ready.");

	public State Run { get; private set; } = null!;

	/// <summary>Star-map simulation speed tier index; survives map scene reloads within a run.</summary>
	public int StarMapSpeedIndex { get; private set; }

	internal void SetStarMapSpeedIndex(int index) =>
		StarMapSpeedIndex = index;

	public Session()
		: this(new SaveGameStore(), PersistenceRegistry.CreateDefault())
	{
	}

	internal Session(
		ISaveGameStorage saveStorage,
		PersistenceRegistry persistenceRegistry)
	{
		_saveStorage = saveStorage
			?? throw new ArgumentNullException(nameof(saveStorage));
		_persistenceRegistry = persistenceRegistry
			?? throw new ArgumentNullException(nameof(persistenceRegistry));
	}

	public bool HasSaveGame => _saveStorage.Exists();

	public SaveStorageResult TrySaveGame(BattleWorld? battleWorld = null)
	{
		if (!IsRunReady())
			return SaveStorageResult.Failed;

		try
		{
			var activeScene = GetTree().CurrentScene?.SceneFilePath
				?? MapScenePath;
			var snapshot = Run.CaptureSnapshot(_persistenceRegistry, battleWorld);
			var document = SaveGameDocument.Create(
				GameVersion.Display,
				activeScene,
				snapshot,
				options: _persistenceRegistry.Options);
			return _saveStorage.TryWrite(document);
		}
		catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
		{
			GameLog.LogException(ex, "Failed to capture save game.");
			return SaveStorageResult.Failed;
		}
	}

	public SaveStorageResult TrySaveBeforeLeavingRun(BattleWorld? battleWorld = null)
	{
		if (_autosaveGateProvider is not null)
		{
			var reason = SaveLoadPolicy.CanSave(_autosaveGateProvider());
			if (reason != SaveBlockReason.None)
			{
				GameLog.Log($"Save blocked: {reason}");
				return SaveStorageResult.Failed;
			}
		}

		return TrySaveGame(battleWorld ?? _autosaveBattleWorldProvider?.Invoke());
	}

	public SaveStorageResult ClearSaveGame() => _saveStorage.TryDelete();

	public LoadResult TryLoadGame()
	{
		var storageResult = _saveStorage.TryRead(out var document);
		var result = SaveLoadResult.Classify(storageResult, document);
		if (result != LoadResult.Success)
			return result;

		State? restored = null;
		try
		{
			var snapshot = ReflectionJson.Read<RunStateSnapshotDto>(
				document!.Payload,
				_persistenceRegistry.Options);
			restored = State.FromSnapshot(snapshot, _persistenceRegistry);
			AdoptRun(restored);
			restored = null;
			NavigateToRunScene();
			return LoadResult.Success;
		}
		catch (JsonException ex)
		{
			GameLog.LogException(ex, "Failed to restore save game (corrupt payload).");
			return LoadResult.Corrupt;
		}
		catch (InvalidDataException ex)
		{
			GameLog.LogException(ex, "Failed to restore save game (invalid data).");
			return LoadResult.Corrupt;
		}
		catch (NotSupportedException ex)
		{
			GameLog.LogException(ex, "Failed to restore save game (unsupported payload shape).");
			return LoadResult.Corrupt;
		}
		catch (Exception ex)
		{
			GameLog.LogException(ex, "Failed to restore save game.");
			return LoadResult.Failed;
		}
		finally
		{
			restored?.Dispose();
		}
	}

	public DevMenuOverlay DevMenu => _devMenu;

	public TutorialDialogHost TutorialDialogHost =>
		_tutorialDialogHost ?? throw new InvalidOperationException("Session tutorial host is not ready.");

	public HintDialogHost HintDialogHost =>
		_hintDialogHost ?? throw new InvalidOperationException("Session hint host is not ready.");

	[DllImport("libc", EntryPoint = "_exit")]
	private static extern void ExitProcess(int status);

	public void Quit() => ExitProcess(0);

	public override void _EnterTree()
	{
		_instance = this;
		var tree = GetTree();
		tree.AutoAcceptQuit = false;
		tree.Root.CloseRequested += Quit;
		ConfigureLogging();
		var cursorTexture = GD.Load<Texture2D>(
			ProjectSettings.GetSetting("display/mouse_cursor/custom_image").AsString());
		using var hoverCursorImage = cursorTexture.GetImage();
		hoverCursorImage.AdjustBcs(1.25f, 1f, 1f);
		Input.SetCustomMouseCursor(
			ImageTexture.CreateFromImage(hoverCursorImage),
			Input.CursorShape.PointingHand,
			ProjectSettings.GetSetting("display/mouse_cursor/custom_image_hotspot").AsVector2());
		GameSettings.ApplySavedVideoConfig();
		GameSettings.ApplySavedAudioConfig();
		GameSettings.ApplyBattleMouseCameraPan(GameSettings.ReadBattleMouseCameraPan());
		GameSettings.ApplyStarMapMouseCameraPan(GameSettings.ReadStarMapMouseCameraPan());
		GameSettings.ApplyCameraMovementInversion(
			GameSettings.ReadInvertHorizontalCameraMovement(),
			GameSettings.ReadInvertVerticalCameraMovement());
		GameSettings.ApplyBattleCameraSensitivity(GameSettings.ReadBattleCameraSensitivity());
		GameSettings.ApplyShowActionLog(GameSettings.ReadShowActionLog());
		GameSettings.ApplyBattleCameraRecenterAfterMovement(GameSettings.ReadBattleCameraRecenterAfterMovement());
		GameSettings.ApplyAutoUnpauseOnMove(GameSettings.ReadAutoUnpauseOnMove());
		GameInputBindings.Apply(GameSettings.ReadKeyBindings());
	}

	public override void _Ready()
	{
		_autosaveScheduler = new AutosaveScheduler(AutosaveIntervalSeconds);
		var devMenuLayer = new CanvasLayer { Layer = 20 };
		AddChild(devMenuLayer);
		_devMenu = new DevMenuOverlay();
		devMenuLayer.AddChild(_devMenu);
		_devMenu.StartBattleRequested += StartDevBattle;
		_devMenu.SetResourceActions(
			() => Run is not null && Run.StarSystem is not null,
			GrantDebugResources);
		_devMenu.SetPilotExperienceActions(
			() => Run is not null,
			GrantDebugMaxPilotExperience);
		_devMenu.SetDangerActions(
			() => Run is not null && Run.StarSystem is not null,
			BumpDebugDanger);

		var performanceLayer = new CanvasLayer { Layer = 30 };
		AddChild(performanceLayer);
		_fpsLabel = new Label
		{
			AnchorLeft = 1f,
			AnchorRight = 1f,
			OffsetLeft = -120f,
			OffsetTop = 16f,
			OffsetRight = -16f,
			OffsetBottom = 44f,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Right,
		};
		performanceLayer.AddChild(_fpsLabel);
		_fpsLabel.ProcessMode = Node.ProcessModeEnum.Always;

		_tutorialDialogHost = new TutorialDialogHost();
		AddChild(_tutorialDialogHost);
		_hintDialogHost = new HintDialogHost();
		AddChild(_hintDialogHost);

		var clickFeedbackLayer = new CanvasLayer { Layer = 128 };
		AddChild(clickFeedbackLayer);
		clickFeedbackLayer.AddChild(new ClickFeedback());

		var fadeLayer = new CanvasLayer
		{
			Layer = 200,
			ProcessMode = ProcessModeEnum.Always,
		};
		AddChild(fadeLayer);
		_sceneFade = new ColorRect
		{
			Color = new Color(0f, 0f, 0f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			AnchorRight = 1f,
			AnchorBottom = 1f,
		};
		fadeLayer.AddChild(_sceneFade);
		_sceneLoading = new SceneLoadingIndicator();
		fadeLayer.AddChild(_sceneLoading);
	}

	/// <summary>Fades out, swaps scene, then fades in. Prefer this over <see cref="SceneTree.ChangeSceneToFile"/>.</summary>
	public void ChangeSceneToFile(string path) =>
		BeginSceneChange(() => GetTree().ChangeSceneToFile(path));

	/// <summary>Fades out, swaps scene, then fades in. Prefer this over <see cref="SceneTree.ChangeSceneToPacked"/>.</summary>
	public void ChangeSceneToPacked(PackedScene scene) =>
		BeginSceneChange(() => GetTree().ChangeSceneToPacked(scene));

	/// <summary>Fades out, reloads the current scene, then fades in.</summary>
	public void ReloadCurrentScene() =>
		BeginSceneChange(() => GetTree().ReloadCurrentScene());

	/// <summary>Keeps the scene fade opaque after the new scene's first frames. Safe to call off the main thread.</summary>
	internal void HoldSceneFade() => _holdSceneFade = true;

	/// <summary>Lets the scene fade lift. Safe to call off the main thread.</summary>
	internal void ReleaseSceneFade() => _holdSceneFade = false;

	private async void BeginSceneChange(Action changeScene, Func<bool>? waitUnderBlack = null)
	{
		if (_sceneTransitioning)
			return;

		_sceneTransitioning = true;
		_holdSceneFade = false;
		_sceneFade.MouseFilter = Control.MouseFilterEnum.Stop;
		try
		{
			await FadeSceneOverlay(1f);
			_sceneLoading.ShowLoading();
			while (waitUnderBlack?.Invoke() == true)
				await ToSignal(GetTree().CreateTimer(0), SceneTreeTimer.SignalName.Timeout);

			_hintDialogHost?.CloseHint();
			changeScene();
			// The scene swap is deferred, so the new scene's _Ready lands between these frames.
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			while (_holdSceneFade)
				await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			_sceneLoading.Hide();
			await FadeSceneOverlay(0f);
		}
		finally
		{
			_holdSceneFade = false;
			_sceneLoading.Hide();
			_sceneFade.Color = new Color(0f, 0f, 0f, 0f);
			_sceneFade.MouseFilter = Control.MouseFilterEnum.Ignore;
			_sceneTransitioning = false;
		}
	}

	private async Task FadeSceneOverlay(float targetAlpha)
	{
		var tween = CreateTween();
		tween.SetPauseMode(Tween.TweenPauseMode.Process);
		tween.TweenProperty(
				_sceneFade,
				"color",
				new Color(0f, 0f, 0f, targetAlpha),
				SceneFadeSeconds)
			.SetTrans(Tween.TransitionType.Sine)
			.SetEase(Tween.EaseType.InOut);
		await ToSignal(tween, Tween.SignalName.Finished);
	}

	public override void _Process(double delta)
	{
		if (IsRunReady())
			Run.Barks.Tick(delta);

		if (!IsNodeReady() || _fpsLabel is null)
			return;

		_fpsLabel.Text = $"FPS: {Engine.GetFramesPerSecond()}";
		if (_autosaveScheduler.Advance(delta)
			&& _autosaveGateProvider is not null
			&& SaveLoadPolicy.CanSave(_autosaveGateProvider()) == SaveBlockReason.None)
		{
			var result = TrySaveGame(_autosaveBattleWorldProvider?.Invoke());
			if (result != SaveStorageResult.Success)
				GameLog.Log($"Autosave failed: {result}");
		}
	}

	internal void RegisterAutosaveContext(
		Func<BattleWorld?> battleWorldProvider,
		Func<SaveGateState> gateProvider)
	{
		ArgumentNullException.ThrowIfNull(battleWorldProvider);
		ArgumentNullException.ThrowIfNull(gateProvider);
		_autosaveBattleWorldProvider = battleWorldProvider;
		_autosaveGateProvider = gateProvider;
		_autosaveScheduler?.Reset();
	}

	internal void ClearAutosaveContext()
	{
		_autosaveBattleWorldProvider = null;
		_autosaveGateProvider = null;
		_autosaveScheduler?.Reset();
	}

	public override void _ExitTree()
	{
		if (Run is not null)
		{
			Run.BattleReady -= OnBattleReady;
			Run.Dispose();
		}

		if (_instance == this)
			_instance = null;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.F10 })
			return;

		ToggleDevMenu();
		GetViewport().SetInputAsHandled();
	}

	private void ToggleDevMenu()
	{
		if (_devMenu.IsOpen)
			_devMenu.Close();
		else
			_devMenu.Open();
	}

	public void StartDevBattle()
	{
		if (!IsRunReady())
			StartNewRun();

		Run.ActiveBattle = null;
		_devMenu.Close();
		ChangeToBattleScene(devBattle: true);
	}

	private void GrantDebugResources()
	{
		if (Run is null || Run.StarSystem is null)
			return;

		Run.StarSystem.TryGrantDebugResources(ResourceBundle.Create(
			(ResourceId.Credits, 1000),
			(ResourceId.ScrapAlloy, 1000),
			(ResourceId.IndustrialCore, 1000),
			(ResourceId.Fuel, 1000)));
	}

	private void GrantDebugMaxPilotExperience()
	{
		Run?.TryGrantDebugMaxPilotExperience();
	}

	private void BumpDebugDanger()
	{
		Run?.StarSystem?.TryBumpDebugDangerProgression();
	}

	private bool IsRunReady() =>
		Run is not null && Run.StarSystem is not null;

	private static void ConfigureLogging()
	{
		var godotLog = GameLogPaths.GodotLogFilePath();

		GameLog.Configure(GD.Print, GD.PrintErr);

		GameLog.Log("=== grim-space session started ===");
		GameLog.Log($"godot log: {godotLog}");
		GameLog.Log($"OS: {OS.GetName()} {OS.GetVersion()}");

		AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
		TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
	}

	private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
	{
		var ex = args.ExceptionObject as Exception
			?? new Exception(args.ExceptionObject?.ToString() ?? "unknown unhandled exception");
		GameLog.LogException(ex, $"Unhandled exception (terminating={args.IsTerminating})");
	}

	private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args)
	{
		foreach (var ex in args.Exception.InnerExceptions)
			GameLog.LogException(ex, "Unobserved task exception");
		args.SetObserved();
	}

	public void PrepareFirstScene()
	{
		BeginMapScenePreload();
		if (ResourceLoader.LoadThreadedGetStatus(BattleScenePath) == ResourceLoader.ThreadLoadStatus.InvalidResource)
			ResourceLoader.LoadThreadedRequest(BattleScenePath);
	}

	public async Task BeginMapFromMenuAsync(
		double difficultyMultiplier,
		bool tutorialsEnabled,
		string fleetName,
		string flagId)
	{
		if (_beginningMapFromMenu)
			return;

		_beginningMapFromMenu = true;
		try
		{
			PrepareFirstScene();
			var generation = Task.Run(() => State.CreateNewRun(
				Random.Shared.Next(), tutorialsEnabled, difficultyMultiplier, fleetName, flagId));
			while (!generation.IsCompleted)
				await ToSignal(GetTree().CreateTimer(0), SceneTreeTimer.SignalName.Timeout);
			State? run = await generation;
			try
			{
				await WaitForMapScenePreloadAsync();
				ClearSaveGame();
				AdoptRun(run);
				run = null;
				NavigateToRunScene();
			}
			finally
			{
				run?.Dispose();
			}
		}
		finally
		{
			_beginningMapFromMenu = false;
		}
	}

	public void StartNewRun()
	{
		ClearSaveGame();
		AdoptRun(State.CreateNewRun(Random.Shared.Next(), GameSettings.ReadShowTutorials()));
	}

	private void AdoptRun(State next)
	{
		if (Run is not null)
		{
			Run.BattleReady -= OnBattleReady;
			Run.Dispose();
		}

		Run = next;
		StarMapSpeedIndex = 0;
		Run.BattleReady += OnBattleReady;
	}

	private void OnBattleReady()
	{
		var holdSeconds = Run.Transitions.ConsumeBattleEntryHoldSeconds();
		Callable.From(() => EnterBattleAfterHold(holdSeconds)).CallDeferred();
	}

	private async void EnterBattleAfterHold(float holdSeconds)
	{
		if (holdSeconds > 0f)
			await ToSignal(GetTree().CreateTimer(holdSeconds), SceneTreeTimer.SignalName.Timeout);

		ChangeToBattleScene();
	}

	private void BeginMapScenePreload()
	{
		if (_preloadedMapScene is not null)
			return;

		var status = ResourceLoader.LoadThreadedGetStatus(MapScenePath);
		if (status == ResourceLoader.ThreadLoadStatus.Loaded)
		{
			_preloadedMapScene = ResourceLoader.LoadThreadedGet(MapScenePath) as PackedScene;
			return;
		}

		if (status == ResourceLoader.ThreadLoadStatus.InvalidResource && !_mapScenePreloadRequested)
		{
			ResourceLoader.LoadThreadedRequest(MapScenePath);
			_mapScenePreloadRequested = true;
		}
	}

	private async Task WaitForMapScenePreloadAsync()
	{
		BeginMapScenePreload();
		while (_preloadedMapScene is null)
		{
			var status = ResourceLoader.LoadThreadedGetStatus(MapScenePath);
			switch (status)
			{
				case ResourceLoader.ThreadLoadStatus.Loaded:
					_preloadedMapScene = ResourceLoader.LoadThreadedGet(MapScenePath) as PackedScene;
					_mapScenePreloadRequested = false;
					return;
				case ResourceLoader.ThreadLoadStatus.Failed:
					_mapScenePreloadRequested = false;
					return;
				case ResourceLoader.ThreadLoadStatus.InvalidResource when !_mapScenePreloadRequested:
					ResourceLoader.LoadThreadedRequest(MapScenePath);
					_mapScenePreloadRequested = true;
					break;
			}

			await ToSignal(GetTree().CreateTimer(0), SceneTreeTimer.SignalName.Timeout);
		}
	}

	private void NavigateToRunScene()
	{
		if (Run.ActiveBattle is not null)
		{
			ChangeToBattleScene();
			return;
		}

		ChangeToMapScene();
	}

	private void ChangeToBattleScene(bool devBattle = false) =>
		BeginSceneChange(
			() =>
			{
				if (!devBattle)
				{
					Run?.CompleteBattleLaunch();
					if (Run?.ActiveBattle is null)
						return;
				}

				_battleScene ??= ResourceLoader.LoadThreadedGetStatus(BattleScenePath) == ResourceLoader.ThreadLoadStatus.InvalidResource
					? GD.Load<PackedScene>(BattleScenePath)
					: ResourceLoader.LoadThreadedGet(BattleScenePath) as PackedScene;
				GetTree().ChangeSceneToPacked(_battleScene!);
			},
			() => !devBattle && Run?.IsBattleLaunching == true);

	private void ChangeToMapScene()
	{
		var scene = TakePreloadedMapScene();
		if (scene is not null)
			ChangeSceneToPacked(scene);
		else
			ChangeSceneToFile(MapScenePath);
	}

	private PackedScene? TakePreloadedMapScene()
	{
		if (_preloadedMapScene is not null)
		{
			var scene = _preloadedMapScene;
			_preloadedMapScene = null;
			_mapScenePreloadRequested = false;
			return scene;
		}

		if (!_mapScenePreloadRequested)
			return null;

		var status = ResourceLoader.LoadThreadedGetStatus(MapScenePath);
		if (status != ResourceLoader.ThreadLoadStatus.Loaded)
			return null;

		_mapScenePreloadRequested = false;
		return ResourceLoader.LoadThreadedGet(MapScenePath) as PackedScene;
	}
}
