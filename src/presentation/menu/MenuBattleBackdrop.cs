using System.Threading.Tasks;
using Godot;
using GrimSpace.Application;
using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Log;
using GrimSpace.Math.Grid;
using GrimSpace.Presentation.Graphics;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Maneuvering;
using GrimSpace.World.Factions;

namespace GrimSpace.Presentation.Menu;

/// <summary>
/// Scripted skirmish for the main menu: real ships and actions are committed through the battle
/// engine once, then the recorded beats are replayed on a loop. Simultaneous beats replay each
/// actor's slice of history on its own replay player so ships animate in parallel.
/// </summary>
public partial class MenuBattleBackdrop : Node3D
{
	private sealed record ScriptedShip(string Id, EType Chassis, ETeam Team, Coord Position, Coord Fore, EChassisBuffOffer[] Buffs, int? HullPoints = null);

	private sealed record Beat(IAction[] Actions, bool Simultaneous, double PauseAfterSeconds = 0);

	private sealed record BattleScript(
		int GridSize,
		float BackdropRadius,
		ScriptedShip[] Ships,
		BattleHazardSpawn[] Asteroids,
		Beat[] Beats,
		Vector3 CameraOffset,
		Vector3 CameraLookOffset,
		float CameraFov,
		float RightSpawnScreenX,
		float SunYawDegrees,
		float SunPitchDegrees,
		double LoopDelaySeconds);

	private const string Fighter = "menu-fighter";
	private const string Gooper = "menu-gooper";
	private const string Stalker = "menu-stalker";
	private const string Hostile = "menu-hostile";
	private const string SmokeShaderPath = "res://assets/shaders/menu_smoke.gdshader";
	private const ulong PreparationFrameBudgetUsec = 4_000;
	private const double WarmupPlaybackSpeed = 4;

	// Long flights would otherwise push ships into Overdrive and turn the hits into kills.
	private static readonly EChassisBuffOffer[] HeatHeadroom =
		[EChassisBuffOffer.HeatCapacity, EChassisBuffOffer.HeatCapacity, EChassisBuffOffer.HeatCapacity];

	// One battle: allies take turns against the same enemy; idle allies wait in the blacked-out spawn column.
	private static readonly BattleScript Script = new(
		GridSize: 21,
		BackdropRadius: 111f,
		Ships:
		[
			new(Fighter, EType.Fighter, ETeam.Player, new Coord(0, 10, 10), new Coord(1, 0, 0), HeatHeadroom),
			new(Gooper, EType.IndustrialGooper, ETeam.Player, new Coord(0, 8, 10), new Coord(1, 0, 0), HeatHeadroom),
			new(Stalker, EType.Rogue, ETeam.Player, new Coord(0, 13, 10), new Coord(1, 0, 0), HeatHeadroom),
			// The enemy absorbs every ally's shot in the same battle, so it needs hull for all of them.
			new(Hostile, EType.Fighter, ETeam.Enemy, new Coord(20, 10, 10), new Coord(-1, 0, 0), HeatHeadroom, HullPoints: 2000),
		],
		Asteroids:
		[
			Rock(new Coord(7, 12, 13), new Coord(8, 12, 13)),
			Rock(new Coord(13, 8, 12), new Coord(13, 9, 12), new Coord(14, 8, 12)),
			Rock(new Coord(10, 13, 15)),
			Rock(new Coord(15, 12, 11)),
			Rock(new Coord(6, 8, 11), new Coord(6, 8, 12)),
			Rock(new Coord(11, 7, 14), new Coord(12, 7, 14), new Coord(11, 6, 14), new Coord(11, 7, 15)),
			Rock(new Coord(3, 14, 16), new Coord(4, 14, 16)),
			Rock(new Coord(17, 6, 15)),
			Rock(new Coord(18, 13, 13), new Coord(18, 14, 13)),
			Rock(new Coord(2, 6, 13)),
			Rock(new Coord(9, 15, 18), new Coord(10, 15, 18), new Coord(9, 16, 18)),
			Rock(new Coord(15, 4, 17)),
			Rock(new Coord(5, 11, 6)),
			Rock(new Coord(16, 9, 5)),
		],
		Beats:
		[
			new([..Fly(Fighter, 7), ..Fly(Hostile, 7)], Simultaneous: true, PauseAfterSeconds: 1.0),
			new([new LightningCannonAction(Fighter)], Simultaneous: false, PauseAfterSeconds: 1.2),
			new([..TurnAndFly(Fighter, 7), ..TurnAndFly(Hostile, 7)], Simultaneous: true),
			// Off camera: the fighter clears the lane and the gooper climbs into it.
			new([
					new HeadingTurnAction(Fighter, EHeadingTurn.PitchUp),
					..Fly(Fighter, 2),
					new HeadingTurnAction(Gooper, EHeadingTurn.PitchUp),
					..Fly(Gooper, 2),
					new HeadingTurnAction(Gooper, EHeadingTurn.PitchDown),
				],
				Simultaneous: true,
				PauseAfterSeconds: 2),

			new([..Fly(Gooper, 9), ..TurnAndFly(Hostile, 8)], Simultaneous: true, PauseAfterSeconds: 1.0),
			new([new RamAction(Gooper)], Simultaneous: false, PauseAfterSeconds: 1.2),
			new([..TurnAndFly(Gooper, 11), ..TurnAndFly(Hostile, 8)], Simultaneous: true, PauseAfterSeconds: 3),

			new([..Fly(Stalker, 10), ..TurnAndFly(Hostile, 10)], Simultaneous: true, PauseAfterSeconds: 1.0),
			new([new HighVelocityRodAction(Stalker, ESpatialOrientation.Ventral)], Simultaneous: false, PauseAfterSeconds: 1.2),
			new([..TurnAndFly(Stalker, 10), ..TurnAndFly(Hostile, 10)], Simultaneous: true),
		],
		CameraOffset: new Vector3(-7f, 3f, -34f),
		CameraLookOffset: new Vector3(0f, 1.2f, 0f),
		CameraFov: 45f,
		RightSpawnScreenX: 1.08f,
		SunYawDegrees: -38f,
		SunPitchDegrees: -9f,
		LoopDelaySeconds: 3);

	private readonly List<TurnReplay> _beats = [];
	private readonly List<TurnReplayPlayer> _players = [];
	private readonly List<Resource> _preloadedAssets = [];
	private Dictionary<string, ETeam> _teams = null!;
	private BattleView _battleView = null!;
	private int _beatIndex;
	private int _playersRunning;
	private Camera3D _camera = null!;
	private ShaderMaterial _edgeFade = null!;
	private DirectionalLight3D _sunLight = null!;
	private Vector3 _sunPosition;
	private SceneTreeTimer? _beatTimer;
	private Action? _onBeatTimeout;
	private TaskCompletionSource? _warmupBeatDone;
	private ulong _startupStageAt;
	private ulong _lastStartupDrawAt;
	private ulong _worstStartupFrameUsec;
	private int _longStartupFrames;
	private bool _measuringStartup;
	private string _startupVisualStage = "menu";
	private string _submittedStartupStage = "";
	private string _lastDrawnStartupStage = "";

	public event Action? InitialBackdropRendered;
	public event Action? BattlePlaybackRendered;
	public event Action? PreparationFailed;

	public bool IsInitialBackdropReady { get; private set; }

	public override async void _Ready()
	{
		try
		{
			await PrepareAsync();
		}
		catch (Exception ex)
		{
			GameLog.LogException(ex, "Menu background preparation failed.");
			if (IsInstanceValid(this) && IsInsideTree())
			{
				StopStartupMeasurement();
				PreparationFailed?.Invoke();
			}
		}
	}

	private async Task PrepareAsync()
	{
		_startupStageAt = _lastStartupDrawAt = Time.GetTicksUsec();
		GameLog.Log($"[Menu startup] backdrop ready entered at {_startupStageAt / 1000.0:F1} ms since engine start.");
		RenderingServer.FramePreDraw += OnStartupFramePreDraw;
		RenderingServer.FramePostDraw += OnStartupFramePostDraw;
		_measuringStartup = true;
		GetTree().NodeAdded += QuietSfx;
		if (!await WaitForDrawAsync())
			return;

		var initialAssets = PreloadAssets(InitialAssetPaths());
		var recordedBattle = Task.Run(RecordBeats);
		await Task.WhenAll(initialAssets, recordedBattle);
		if (!initialAssets.Result || !IsInstanceValid(this) || !IsInsideTree())
			return;

		var (beats, asteroids) = recordedBattle.Result;
		_beats.AddRange(beats);
		LogStartupStage("initial resources loaded and replay prepared");
		var battleAssets = PreloadAssets(BattleAssetPaths());
		_teams = Script.Ships.ToDictionary(ship => ship.Id, ship => ship.Team);
		var grid = new Math.Grid.Grid(Script.GridSize, Script.GridSize, Script.GridSize);
		var center = WorldMapping.GridCenter(grid);
		_camera = new Camera3D { Fov = Script.CameraFov, Current = true };
		AddChild(_camera);
		_camera.Position = center + Script.CameraOffset;
		_camera.LookAt(center + Script.CameraLookOffset);

		var environment = SpaceBackdrop.CreateWorldEnvironment();
		AddChild(environment);
		LogStartupStage("star environment created");
		AddSunSky(center);
		LogStartupStage("sun created");
		AddChild(CreateEdgeFade());
		GetViewport().SizeChanged += UpdateEdgeFade;
		UpdateEdgeFade();
		AddCarrier(center);
		LogStartupStage("initial composition created");
		_startupVisualStage = "static backdrop";

		if (!await WaitForDrawAsync())
			return;

		IsInitialBackdropReady = true;
		InitialBackdropRendered?.Invoke();
		LogStartupStage("static backdrop rendered; menu ready");

		if (!await WaitForDrawAsync())
			return;

		var battleAssetsLoaded = await battleAssets;
		if (!battleAssetsLoaded || !IsInstanceValid(this) || !IsInsideTree())
			return;
		LogStartupStage("battle resources loaded");
		var deferredAssets = PreloadAssets(DeferredAssetPaths());

		var staging = new SubViewport
		{
			Name = "BattlePreparation",
			Size = new Vector2I(128, 128),
			OwnWorld3D = true,
			Msaa3D = GetViewport().Msaa3D,
			ScreenSpaceAA = GetViewport().ScreenSpaceAA,
			UseTaa = GetViewport().UseTaa,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
		};
		AddChild(staging);
		staging.AddChild(new WorldEnvironment { Environment = environment.Environment });
		if (_sunLight.Duplicate() is not DirectionalLight3D light)
			throw new InvalidOperationException("Could not duplicate menu lighting for battle preparation.");
		staging.AddChild(light);
		var preparationCamera = new Camera3D
		{
			Position = center + new Vector3(0f, 0f, -Script.BackdropRadius),
			Fov = 90f,
			Current = true,
		};
		staging.AddChild(preparationCamera);
		preparationCamera.LookAt(center);
		LogStartupStage("offscreen viewport created");

		var asteroidView = new BoardAsteroidView { Name = "Asteroids" };
		staging.AddChild(asteroidView);
		var batchStarted = Time.GetTicksUsec();
		foreach (var asteroid in asteroids)
		{
			asteroidView.Build(_camera, [asteroid]);
			if (Time.GetTicksUsec() - batchStarted < PreparationFrameBudgetUsec)
				continue;
			if (!await WaitForDrawAsync())
				return;
			batchStarted = Time.GetTicksUsec();
		}
		LogStartupStage("asteroids built");
		if (!await WaitForDrawAsync())
			return;

		asteroidView.Reparent(this, keepGlobalTransform: false);
		asteroidView.EnableAmbientDrift();
		LogStartupStage("asteroids revealed");

		_battleView = new BattleView { Name = "BattleView" };
		_battleView.ShieldTintForActor = id => ShieldFaceMaterials.TeamTint(_teams[id]);
		staging.AddChild(_battleView);
		foreach (var state in _beats[0].StartStates.Values)
		{
			_battleView.Ensure(state, ColorFor(state.Id));
			LogStartupStage($"ship {state.Id} built offscreen");
			if (!await WaitForDrawAsync())
				return;
		}
		LogStartupStage("ships bound");

		if (!await CreatePlayersAsync(staging))
			return;

		if (!await deferredAssets || !IsInstanceValid(this) || !IsInsideTree())
			return;
		LogStartupStage("deferred resources loaded");
		if (!await WarmUpBattleAsync())
			return;
		LogStartupStage("battle effects and shaders warmed");

		foreach (var player in _players)
			player.QueueFree();
		_players.Clear();
		if (!await CreatePlayersAsync(this))
			return;

		if (!await WaitForDrawAsync())
			return;

		staging.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
		_battleView.Reparent(this, keepGlobalTransform: false);
		staging.QueueFree();
		PlayBeat(0);
		LogStartupStage("prepared battle revealed and playback started");
		_startupVisualStage = "battle playback";
		if (!await WaitForDrawAsync())
			return;

		BattlePlaybackRendered?.Invoke();
	}

	private async Task<bool> CreatePlayersAsync(Node parent)
	{
		var batchStarted = Time.GetTicksUsec();
		foreach (var _ in Script.Ships)
		{
			var player = new TurnReplayPlayer { LogTimings = false };
			player.Configure(
				_battleView.UnitViews,
				ColorFor,
				(state, color) => _battleView.Ensure(state, color),
				_battleView.Remove,
				SyncViews,
				_ => { },
				_ => { },
				_ => { });
			player.PlaybackComplete += OnPlayerFinished;
			parent.AddChild(player);
			_players.Add(player);
			if (Time.GetTicksUsec() - batchStarted < PreparationFrameBudgetUsec)
				continue;
			if (!await WaitForDrawAsync())
				return false;
			batchStarted = Time.GetTicksUsec();
		}

		return true;
	}

	/// <summary>
	/// Plays the whole script once, fast, in the undisplayed viewport so every effect, material and
	/// shader the visible loop uses is already compiled and cached when playback is revealed.
	/// </summary>
	private async Task<bool> WarmUpBattleAsync()
	{
		foreach (var player in _players)
			player.PlaybackSpeed = WarmupPlaybackSpeed;
		for (var index = 0; index < _beats.Count; index++)
		{
			var beatDone = new TaskCompletionSource();
			_warmupBeatDone = beatDone;
			PlayBeat(index);
			await beatDone.Task;
			if (!IsInstanceValid(this) || !IsInsideTree())
				return false;
		}

		_warmupBeatDone = null;
		return true;
	}

	private async Task<bool> WaitForDrawAsync()
	{
		var tree = GetTree();
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		if (!IsInstanceValid(this) || !IsInsideTree())
			return false;

		await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		return IsInstanceValid(this) && IsInsideTree();
	}

	private void LogStartupStage(string stage)
	{
		var now = Time.GetTicksUsec();
		GameLog.Log($"[Menu startup] {stage}: {(now - _startupStageAt) / 1000.0:F1} ms; engine elapsed {now / 1000.0:F1} ms.");
		_startupStageAt = now;
	}

	private void OnStartupFramePreDraw() =>
		_submittedStartupStage = _startupVisualStage;

	private void OnStartupFramePostDraw()
	{
		var now = Time.GetTicksUsec();
		var interval = now - _lastStartupDrawAt;
		_lastStartupDrawAt = now;
		_worstStartupFrameUsec = System.Math.Max(_worstStartupFrameUsec, interval);
		if (interval > 50_000)
		{
			_longStartupFrames++;
			GameLog.Log($"[Menu startup] long draw interval: {interval / 1000.0:F1} ms; engine elapsed {now / 1000.0:F1} ms.");
		}

		if (_submittedStartupStage == _lastDrawnStartupStage)
			return;

		_lastDrawnStartupStage = _submittedStartupStage;
		GameLog.Log($"[Menu startup] first draw submitted for {_submittedStartupStage}: engine elapsed {now / 1000.0:F1} ms.");
		if (!_submittedStartupStage.StartsWith("battle playback", StringComparison.Ordinal))
			return;

		GameLog.Log($"[Menu startup] through first playback draw: {_longStartupFrames} intervals over 50 ms; worst {_worstStartupFrameUsec / 1000.0:F1} ms.");
		StopStartupMeasurement();
	}

	private void StopStartupMeasurement()
	{
		if (!_measuringStartup)
			return;

		_measuringStartup = false;
		RenderingServer.FramePreDraw -= OnStartupFramePreDraw;
		RenderingServer.FramePostDraw -= OnStartupFramePostDraw;
	}

	private Task<bool> PreloadAssets(IEnumerable<string> paths)
	{
		var completion = new TaskCompletionSource<bool>();
		var pending = new List<string>();
		var failures = new List<string>();
		foreach (var path in paths.Distinct())
		{
			var status = ResourceLoader.LoadThreadedGetStatus(path);
			var error = status == ResourceLoader.ThreadLoadStatus.InvalidResource
				? ResourceLoader.LoadThreadedRequest(path, useSubThreads: true)
				: Error.Ok;
			if (error == Error.Ok)
				pending.Add(path);
			else
				failures.Add($"'{path}': {error}");
		}

		// Drain requests even if the menu exits before loading finishes.
		var tree = GetTree();
		tree.ProcessFrame += CollectAssets;
		void CollectAssets()
		{
			for (var i = pending.Count - 1; i >= 0; i--)
			{
				var path = pending[i];
				var status = ResourceLoader.LoadThreadedGetStatus(path);
				if (status == ResourceLoader.ThreadLoadStatus.InProgress)
					continue;

				pending.RemoveAt(i);
				if (status == ResourceLoader.ThreadLoadStatus.Loaded
					&& ResourceLoader.LoadThreadedGet(path) is { } resource)
					_preloadedAssets.Add(resource);
				else
					failures.Add($"'{path}': {status}");
			}
			if (pending.Count == 0)
			{
				tree.ProcessFrame -= CollectAssets;
				if (failures.Count > 0)
				{
					GameLog.LogException(new InvalidOperationException(
						$"Could not preload menu resources: {string.Join("; ", failures)}."),
						"Menu resource preload failed.");
					if (IsInstanceValid(this) && IsInsideTree())
					{
						StopStartupMeasurement();
						PreparationFailed?.Invoke();
					}
				}
				completion.SetResult(failures.Count == 0);
			}
		}
		CollectAssets();
		return completion.Task;
	}

	private static IEnumerable<string> InitialAssetPaths() =>
	[
		SpaceBackdrop.StarsTexturePath,
		RedDwarfSun.SurfaceTexturePath,
		RedDwarfSun.SurfaceShaderPath,
		StarCorona.ShaderPath,
		SmokeShaderPath,
		..RuinedCarrierBackdrop.ResourcePaths,
	];

	private static IEnumerable<string> BattleAssetPaths() =>
	[
		ShipMesh.FighterPath,
		ShipMesh.RoguePath,
		IndustrialGooperMesh.ModelPath,
		BoardAsteroidView.PackPath,
		BoardAsteroidView.MetallicPackPath,
		ShieldFaceMaterials.ShaderPath,
		ShieldFaceMaterials.LinkShaderPath,
		..FlameHaloView.FramePaths,
		PresentationSfx.ShipMovementPath,
		PresentationSfx.ShieldChangeHumPath,
		PresentationSfx.ShieldPowerDownPath,
	];

	private static IEnumerable<string> DeferredAssetPaths() =>
	[
		LightningCannonEffect.ScenePath,
		HighVelocityRodEffect.ScenePath,
		UnitView.RamBillboardTexturePath,
		..OneShotParticles.HitResourcePaths,
		PresentationSfx.LightningCannonFirePath,
		PresentationSfx.LightningCannonMountChargePath,
		PresentationSfx.LightningCannonHitPath,
		PresentationSfx.RamLaunchPath,
		PresentationSfx.RamImpactPath,
		PresentationSfx.HighVelocityRodFirePath,
	];

	public override void _ExitTree()
	{
		StopStartupMeasurement();
		GetTree().NodeAdded -= QuietSfx;
		GetViewport().SizeChanged -= UpdateEdgeFade;
		CancelBeatTimer();
		_warmupBeatDone?.TrySetResult();
		_warmupBeatDone = null;
		_preloadedAssets.Clear();
	}

	// Battle SFX players are created deep inside views; rerouting on tree entry catches them before they Play().
	private void QuietSfx(Node node)
	{
		if (!IsAncestorOf(node))
			return;
		switch (node)
		{
			case AudioStreamPlayer3D player: player.Bus = AudioBuses.MenuSfx; break;
			case AudioStreamPlayer player: player.Bus = AudioBuses.MenuSfx; break;
			case AudioStreamPlayer2D player: player.Bus = AudioBuses.MenuSfx; break;
		}
	}

	// The battle sun direction is fixed, so the sky is rotated around the grid instead to frame the sun.
	private Transform3D SkyFraming(Vector3 center)
	{
		var basis = new Basis(_camera.GlobalBasis.X, Mathf.DegToRad(Script.SunPitchDegrees))
			* new Basis(Vector3.Up, Mathf.DegToRad(Script.SunYawDegrees));
		return new Transform3D(basis, center - basis * center);
	}

	private void AddSunSky(Vector3 center)
	{
		var yaw = SkyFraming(center);
		var light = new DirectionalLight3D();
		_sunLight = light;
		AddChild(light);
		RedDwarfSun.Configure(light, center, Script.BackdropRadius);
		var sun = RedDwarfSun.CreateVisual(center, Script.BackdropRadius);
		AddChild(sun);
		_sunPosition = yaw * sun.GlobalPosition;
		foreach (var node in new Node3D[] { light, sun })
			node.GlobalTransform = yaw * node.GlobalTransform;
	}

	private void AddCarrier(Vector3 center)
	{
		var yaw = SkyFraming(center);
		var skyCamera = new Camera3D();
		AddChild(skyCamera);
		skyCamera.GlobalTransform = yaw.AffineInverse() * _camera.GlobalTransform;
		var carrier = RuinedCarrierBackdrop.Create(center, Script.BackdropRadius, skyCamera);
		RemoveChild(skyCamera);
		skyCamera.Free();
		AddChild(carrier);
		carrier.GlobalTransform = yaw * carrier.GlobalTransform;
	}

	private CanvasLayer CreateEdgeFade()
	{
		_edgeFade = new ShaderMaterial
		{
			Shader = GD.Load<Shader>(SmokeShaderPath)
				?? throw new InvalidOperationException($"Could not load menu smoke shader '{SmokeShaderPath}'."),
		};
		var layer = new CanvasLayer { Name = "EdgeFade", Layer = -2 };
		layer.AddChild(new ColorRect
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Material = _edgeFade,
		});
		return layer;
	}

	// An off-axis frustum shifts the picture so right-side ships spawn just past the screen edge; left-side ships spawn
	// inside the menu haze, which clears partway to the innermost position any beat reaches.
	private void UpdateEdgeFade()
	{
		var size = GetViewport().GetVisibleRect().Size;
		var aspect = size.X / size.Y;
		var height = 2f * _camera.Near * Mathf.Tan(Mathf.DegToRad(Script.CameraFov) / 2f);
		_camera.SetFrustum(height, Vector2.Zero, _camera.Near, _camera.Far);
		float ScreenX(Coord cell) => _camera.UnprojectPosition(WorldMapping.ToWorld(cell)).X / size.X;

		var spawnXs = _beats[0].StartStates.Values.Select(state => ScreenX(state.Position));
		var shift = Script.RightSpawnScreenX - spawnXs.Max();
		_camera.SetFrustum(height, new Vector2(-shift * height * aspect, 0f), _camera.Near, _camera.Far);

		var leftSpawn = _beats[0].StartStates.Values.Min(state => ScreenX(state.Position));
		var leftHold = _beats
			.SelectMany(beat => beat.EndStates.Values)
			.Where(state => state.Position.X > 0 && state.Position.X < Script.GridSize - 1)
			.Min(state => ScreenX(state.Position));
		const float shipMargin = 0.06f;
		var black = leftSpawn + shipMargin;
		_edgeFade.SetShaderParameter("lane", new Vector2(black, Mathf.Lerp(black, leftHold, 0.7f)));

		var sun = _camera.UnprojectPosition(_sunPosition) / size;
		var rim = _camera.UnprojectPosition(_sunPosition + _camera.GlobalBasis.Y * Script.BackdropRadius * RedDwarfSun.RadiusScale) / size;
		_edgeFade.SetShaderParameter("sun", new Vector3(sun.X, sun.Y, sun.DistanceTo(rim) * 1.3f));
		_edgeFade.SetShaderParameter("aspect", aspect);
	}

	private static (List<TurnReplay> Beats, IReadOnlyList<Asteroid> Asteroids) RecordBeats()
	{
		var encounter = new BattleEncounter
		{
			Id = "menu-battle",
			Seed = 0,
			Objective = EObjective.EliminateOpponents,
			WorldHazards = Script.Asteroids,
			Spawns = Script.Ships.Select(ship => new BattleSpawn
			{
				Ship = CreateShip(ship),
				Team = ship.Team,
				Faction = ship.Team == ETeam.Player ? EFaction.Player : EFaction.TheOptimality,
				Position = ship.Position,
				Fore = ship.Fore,
				Dorsal = Coord.Up,
				ExecutionAgent = new UserExecutionAgent(),
			}).ToArray(),
		};
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter, Script.GridSize);
		var engine = battle.Engine;
		var asteroids = engine.World.Asteroids.ToList();
		var beats = new List<TurnReplay>();

		foreach (var beat in Script.Beats)
		{
			var start = Snapshot(engine.World);
			var historyStart = engine.History().Count;
			engine.Commit([..Script.Ships.Select(ship => (IAction)new TurnUpkeepAction(ship.Id))]);
			foreach (var action in beat.Actions)
			{
				var before = engine.History().Count;
				engine.Commit(action);
				if (engine.History().Count == before)
					throw new InvalidOperationException($"Menu battle script action was rejected by the engine: {action}");
			}

			var end = Snapshot(engine.World);
			if (end.Values.FirstOrDefault(state => !state.IsAlive) is { } dead)
				throw new InvalidOperationException($"Menu battle script killed {dead.Id}; every ship must fly off screen.");
			beats.Add(new TurnReplay(start, engine.History().Skip(historyStart).ToArray(), end));
		}

		return (beats, asteroids);
	}

	private void PlayBeat(int index)
	{
		_beatIndex = index;
		var beat = _beats[index];
		var replays = Script.Beats[index].Simultaneous
			? Script.Beats[index].Actions.Select(action => action.ActorId).Distinct().Select(id => SliceFor(beat, id)).ToArray()
			: [beat];

		_playersRunning = replays.Length;
		for (var i = 0; i < replays.Length; i++)
			_players[i].ResetToLive(replays[i].StartStates, replays[i].EndStates);
		for (var i = 0; i < replays.Length; i++)
			_players[i].Play(replays[i], index + 1, _teams);
	}

	private void OnPlayerFinished()
	{
		if (--_playersRunning > 0)
			return;
		if (_warmupBeatDone is { } warmupBeatDone)
		{
			warmupBeatDone.TrySetResult();
			return;
		}

		var pause = Script.Beats[_beatIndex].PauseAfterSeconds;
		var next = _beatIndex + 1;
		if (next == _beats.Count)
		{
			next = 0;
			pause += Script.LoopDelaySeconds;
		}

		CancelBeatTimer();
		_onBeatTimeout = () =>
		{
			_beatTimer = null;
			_onBeatTimeout = null;
			if (!IsInstanceValid(this) || !IsInsideTree())
				return;
			PlayBeat(next);
		};
		_beatTimer = GetTree().CreateTimer(pause);
		_beatTimer.Timeout += _onBeatTimeout;
	}

	private void CancelBeatTimer()
	{
		if (_beatTimer is not null && _onBeatTimeout is not null)
			_beatTimer.Timeout -= _onBeatTimeout;
		_beatTimer = null;
		_onBeatTimeout = null;
	}

	private void SyncViews(IReadOnlyDictionary<string, ActorState> states)
	{
		foreach (var (id, state) in states)
		{
			if (!state.IsAlive)
			{
				_battleView.Remove(id);
				continue;
			}

			_battleView.Ensure(state, ColorFor(id));
			_battleView.UnitViews[id].Sync(state);
		}
	}

	private Color ColorFor(string actorId) =>
		_teams.TryGetValue(actorId, out var team) && team == ETeam.Enemy
			? new Color(0.9f, 0.25f, 0.2f)
			: new Color(0.25f, 0.85f, 0.35f);

	/// <summary>Records follow the action that produced them, so they are attributed to that action's actor.</summary>
	private static TurnReplay SliceFor(TurnReplay beat, string actorId)
	{
		string? owner = null;
		var history = beat.History.Where(entry =>
		{
			if (entry is IAction action)
				owner = action.ActorId;
			return owner == actorId;
		}).ToArray();
		return new TurnReplay(
			beat.StartStates.Where(pair => pair.Key == actorId).ToDictionary(),
			history,
			beat.EndStates.Where(pair => pair.Key == actorId).ToDictionary());
	}

	private static Dictionary<string, ActorState> Snapshot(BattleWorld world) =>
		world.UnitRegistry.All.ToDictionary(unit => unit.State.Id, unit => unit.State.Clone());

	private static IEnumerable<IAction> Fly(string actorId, int steps) =>
		[new ApDeltaAction(actorId, steps), ..Enumerable.Range(0, steps).Select(_ => new MoveStepAction(actorId))];

	private static IEnumerable<IAction> TurnAndFly(string actorId, int steps) =>
		[new HeadingTurnAction(actorId, EHeadingTurn.Yaw180), ..Fly(actorId, steps)];

	private static ShipInstance CreateShip(ScriptedShip ship)
	{
		var instance = ShipInstance.FromCatalog(ship.Id, ship.Chassis);
		instance.Loadout = instance.Loadout with { ChassisBuffs = ship.Buffs };
		if (ship.HullPoints is { } hull)
		{
			instance.Loadout = instance.Loadout with { BaseHullPoints = hull };
			instance.CurrentHullPoints = hull;
		}
		return instance;
	}

	private static BattleHazardSpawn Rock(Coord origin, params Coord[] extraCells) =>
		new() { Origin = origin, Cells = new HashSet<Coord>([origin, ..extraCells]) };
}
