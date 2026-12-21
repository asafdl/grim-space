using Godot;
using GrimSpace.Battle;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Camera;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.Presentation.Scene;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Camera;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using BoundedGrid = GrimSpace.Math.Grid.Grid;

namespace GrimSpace.Scenes.Dev;

public partial class ReinforcementArrivalPreview : Node3D
{
	private Controller _camera = null!;
	private SimulationBackdropView _backdrop = null!;
	private readonly List<(UnitView View, State Spawn)> _wave = [];
	private OrbitPose _openingPose;
	private Tween? _arrivalSequence;

	public override void _Ready()
	{
		const int size = BattleEncounter.DefaultGridSize;
		var grid = new BoundedGrid(size, size, size);
		var center = WorldMapping.GridCenter(grid);
		_camera = GetNode<Controller>("Camera3D");
		_camera.SetFocus(center, size * WorldMapping.CellSize * 1.75f, 0.65f, 0.45f);
		_openingPose = _camera.CurrentPose;

		_backdrop = new SimulationBackdropView();
		GetNode<Node3D>("BattleBackdrop").AddChild(_backdrop);
		_backdrop.Build(grid, seed: 42, _camera, decorativeAsteroids: true);
		RedDwarfSun.Configure(GetNode<DirectionalLight3D>("DirectionalLight3D"),
			center, size * WorldMapping.CellSize * 0.5f);
		AddBoundaryGrid(size);

		var hud = new BattleHud { Name = "BattleHud" };
		hud.Build();
		AddChild(hud);
		_camera.CameraObstructions = hud.VisibleCameraObstructions;
		hud.SetSimulationVisualsEnabled(true);

		var state = State.FromShipInstance(ShipInstance.FromCatalog("preview", EType.Fighter), Coord.Zero);
		var focus = UnitDisplayState.Capture(state, ActorRuntime.From(null));
		hud.TurnFlowBar.SetUnitVisualResolver(_ =>
			BattleController.CreatePilotTurnVisual("robot_v1:42", focus.Type, Colors.White));
		hud.SetTurnFlowTimeline([new TurnFlowEntry(focus.Id, EndTurnAfter: true)]);
		hud.SetTurnFlowIndex(0);
		hud.TurnFlowBar.SetPlayerPlanning(true);
		hud.Apply(new PresentationFrame
		{
			Mode = EPlayerMode.Move,
			FocusId = focus.Id,
			FocusState = focus,
			MovePaths = [],
			PreviewUnits = new Dictionary<string, UnitDisplayState>(),
			PreviewUnitTeams = new Dictionary<string, ETeam>(),
			GravityWells = [],
			IonStormCells = [],
			AsteroidBelts = [],
			Weapons = WeaponPeek.Empty,
			AreaActions = AreaActionPreviews.Empty,
			Abilities = AbilityLegality.Empty,
			AbilityChoices = [],
			ThreatenedUnitIds = new HashSet<string>(),
			VoidBombPreviews = TurnVolumePreviews.Empty,
			MoveCheckpoints = [],
			ReachableMoveHeadings = new HashSet<Coord>(),
			TurnNumber = 1,
			CanAct = true,
			ActionLogEntries = [],
			PoseHitOpportunities = [],
		}, EBattlePhase.PlayerTurn, allowEndTurn: true);
		var warning = new ReinforcementWarningView { Name = "ReinforcementWarning" };
		AddChild(warning);
		warning.Build(hud.ControlHints, hud.TurnFlowBar);
		warning.Apply(grid, new Coord(1, 0, 0));

		for (var i = 0; i < 3; i++)
		{
			var ship = ShipInstance.FromCatalog($"reinforcement-{i}", EType.Fighter);
			var spawn = State.FromShipInstance(ship, new Coord(size - 2, size / 2, size / 2 - 2 + i * 2));
			var view = new UnitView();
			AddChild(view);
			view.Bind(spawn, Colors.White, ShieldFaceMaterials.TeamTint(ETeam.Enemy));
			view.HideVisual();
			_wave.Add((view, spawn));
		}
		_arrivalSequence = CreateTween();
		_arrivalSequence.TweenInterval(1);
		_arrivalSequence.TweenCallback(Callable.From(FrameWave));
	}

	public override void _Process(double delta) => _backdrop.SyncCamera(_camera);

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Space })
			return;
		_camera.SetFocus(_openingPose.Pivot, _openingPose.Distance, _openingPose.Yaw, _openingPose.Pitch);
		FrameWave();
		GetViewport().SetInputAsHandled();
	}

	private void FrameWave()
	{
		_arrivalSequence?.Kill();
		foreach (var (view, _) in _wave)
			view.HideVisual();

		var positions = _wave.Select(ship => WorldMapping.ToWorld(ship.Spawn.Position)).ToArray();
		_arrivalSequence = CreateTween();
		if (_camera.CalculateOverview(positions, positions) is { } target)
		{
			var duration = CameraTransition.Duration(_camera.CurrentPose, target);
			_camera.TweenFocusOn(target.Pivot, target.Distance, target.Yaw, target.Pitch, duration);
			_arrivalSequence.TweenInterval(duration);
		}

		ReinforcementArrivalPlayback.Queue(_arrivalSequence, _wave,
			(ship, speed) => ship.View.AnimateTeleportArrival(ship.Spawn, speed));
	}

	private void AddBoundaryGrid(int size)
	{
		var extent = size * WorldMapping.CellSize;
		var mesh = new ImmediateMesh();
		mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			VertexColorUseAsAlbedo = true,
		});

		for (var axis = 0; axis < 3; axis++)
		{
			var across = (axis + 1) % 3;
			var depth = (axis + 2) % 3;
			for (var i = 0; i <= size; i++)
			{
				var offset = i * WorldMapping.CellSize;
				mesh.SurfaceSetColor(new Color(0.3f, 0.85f, 1f, i == 0 || i == size ? 0.95f : 0.23f));
				for (var side = 0; side <= 1; side++)
				{
					var start = Vector3.Zero;
					start[across] = offset;
					start[depth] = side * extent;
					AddLine(start, axis, extent);

					if (i > 0 && i < size)
					{
						start[across] = side * extent;
						start[depth] = offset;
						AddLine(start, axis, extent);
					}
				}
			}
		}

		mesh.SurfaceEnd();
		AddChild(new MeshInstance3D { Name = "BattleGridBoundary", Mesh = mesh });

		void AddLine(Vector3 start, int axis, float length)
		{
			mesh.SurfaceAddVertex(start);
			start[axis] = length;
			mesh.SurfaceAddVertex(start);
		}
	}
}
