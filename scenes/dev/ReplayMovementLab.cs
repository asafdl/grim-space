using Godot;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.Units;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Dev;

public partial class ReplayMovementLab : Node3D
{
	private const float SegmentSeconds = 0.7f;
	private const float HoldSeconds = 3f;
	private static readonly Vector3[] ReversalPath =
	[
		new(-5, -2, 2), new(-3.5f, -2, 2), new(-2, 2, 2),
		new(0.5f, -2, 2), new(2, -2, 2),
	];
	// Battle enemy pace: ReplayTiming.MoveStepSeconds (0.14) × 1.6.
	private const float FiringSegmentSeconds = 0.22f;
	private const float ImpactPauseSeconds = 0.52f;
	private const float StingLeadSeconds = 0.05f;
	private static readonly Vector3 TargetPosition = new(0, 0, -4);
	private sealed record Scenario(
		string Name, Vector3[] Route, Basis[]? Headings = null,
		int[]? FireAt = null, float Segment = SegmentSeconds,
		State[]? ReplayStates = null, MoveStepAction[]? ReplayMoves = null);
	private Scenario[] _scenarios = [];
	private int _scenario = 7;
	private bool IsPacingComparison => _scenario == 6;
	private float FiringPause => IsPacingComparison && _cinematic ? 0.3f : ImpactPauseSeconds;
	private float PlaybackDuration => IsPacingComparison
		? Enumerable.Range(0, Route.Length - 1).Sum(PacingSegmentSeconds) + FireAt.Length * FiringPause
		: (Route.Length - 1) * Current.Segment + (_cinematic ? 0 : FireAt.Length * ImpactPauseSeconds);
	private Scenario Current => _scenarios[_scenario];
	private Vector3[] Route => Current.Route;
	private int[] FireAt => Current.FireAt ?? [];
	private Node3D _routeView = null!;
	private HazardBurstView _bursts = null!;
	private MeshInstance3D? _target;
	private int _shotsFired;
	private UnitView _ship = null!;
	private Label _label = null!;
	private Basis _flightBasis;
	private float _elapsed;
	private bool _cinematic = true;
	private bool _fadingTrails = true;
	private bool _simulationTrails;
	private bool _finished;
	private string _pacingPhase = "";
	private int _replayStep;

	public override void _Ready()
	{
		AddChild(new WorldEnvironment
		{
			Environment = new Godot.Environment
			{
				BackgroundMode = Godot.Environment.BGMode.Color,
				BackgroundColor = new Color(0.008f, 0.012f, 0.022f),
				AmbientLightSource = Godot.Environment.AmbientSource.Color,
				AmbientLightColor = new Color(0.65f, 0.72f, 0.85f),
				AmbientLightEnergy = 0.8f,
				GlowEnabled = true,
				GlowIntensity = 0.5f,
				GlowHdrThreshold = 1.5f,
			},
		});
		AddChild(new DirectionalLight3D
		{
			RotationDegrees = new Vector3(-48, -28, 0),
			LightEnergy = 1.8f,
		});
		var camera = new Camera3D
		{
			Position = new Vector3(12, 12, 17),
			Current = true,
			Fov = 40,
		};
		AddChild(camera);
		camera.LookAt(new Vector3(0, 1, 0));
		_scenarios = CreateScenarios();
		_routeView = new Node3D();
		AddChild(_routeView);
		// HazardBurstView places shots at WorldMapping cell centres; this offset maps Coord(n) to world 2n.
		_bursts = new HazardBurstView { Position = new Vector3(-1, -1, -1) };
		AddChild(_bursts);
		BuildRoute();

		var state = State.FromShipInstance(
			ShipCatalog.CreateInstance("movement-lab-fighter", EType.Fighter), Coord.Zero);
		_ship = new UnitView();
		AddChild(_ship);
		_ship.Bind(state, Colors.White);
		_ship.SetReplayActive(true);
		_ship.ConfigureMovementTrail(new Color(0.2f, 0.8f, 1f), _fadingTrails);

		var layer = new CanvasLayer();
		AddChild(layer);
		_label = new Label { Position = new Vector2(24, 24) };
		_label.AddThemeFontSizeOverride("font_size", 22);
		layer.AddChild(_label);
		Restart();
	}

	public override void _Process(double delta)
	{
		_elapsed += (float)delta;
		var duration = PlaybackDuration;
		if (_elapsed >= duration + HoldSeconds)
		{
			Restart();
			return;
		}

		var progress = Progress();
		if (Current.ReplayMoves is not null)
		{
			PlayReplaySteps(progress);
			return;
		}
		_ship.Position = Sample(progress);
		var lead = _cinematic && !IsPacingComparison ? StingLeadSeconds / Current.Segment : 0f;
		if (_shotsFired < FireAt.Length && progress >= FireAt[_shotsFired] - lead)
		{
			_shotsFired++;
			Fire();
		}
		if (IsPacingComparison)
			UpdateLabel();
		var before = Sample(Mathf.Max(0, progress - 0.02f));
		var after = Sample(Mathf.Min(Route.Length - 1, progress + 0.02f));
		var steeringBefore = _cinematic ? Sample(Mathf.Max(0, progress - 0.35f)) : before;
		var steeringAfter = _cinematic ? Sample(Mathf.Min(Route.Length - 1, progress + 0.35f)) : after;
		var headings = _scenarios[_scenario].Headings;
		var direction = (steeringAfter - steeringBefore).Normalized();
		if (headings is not null)
		{
			var index = Mathf.Min((int)progress, headings.Length - 2);
			_flightBasis = headings[index].Slerp(headings[index + 1], progress - index);
			_ship.Basis = _flightBasis;
		}
		else if (direction.LengthSquared() > 0.0001f)
		{
			var target = new Basis(new Quaternion(_flightBasis.Z, direction)) * _flightBasis;
			var blend = _cinematic ? 1f - Mathf.Exp(-8f * (float)delta) : 1f;
			_flightBasis = new Basis(_flightBasis.GetRotationQuaternion()
				.Slerp(target.GetRotationQuaternion(), blend).Normalized());
			var bank = _cinematic
				? Mathf.Clamp((before - _ship.Position).Cross(after - _ship.Position).Y * 180f, -0.5f, 0.5f)
				: 0f;
			_ship.Basis = _flightBasis * new Basis(Vector3.Back, bank);
		}

		if (!_finished && _elapsed >= duration)
		{
			_finished = true;
			_ship.SetMovementTrailEmitting(false);
			if (_scenario == 1)
			{
				_flightBasis = Basis.LookingAt(-(Route[^1] - Route[^2]).Normalized(), Vector3.Up);
				_ship.Basis = _flightBasis;
			}
		}
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;
		if (key.Keycode == Key.S)
		{
			_simulationTrails = !_simulationTrails;
			_ship.SetMovementTrailSimulationEnabled(_simulationTrails);
			UpdateLabel();
			GetViewport().SetInputAsHandled();
			return;
		}
		if (key.Keycode == Key.Space && Current.ReplayMoves is null)
			_cinematic = !_cinematic;
		else if (key.Keycode == Key.F)
		{
			_fadingTrails = !_fadingTrails;
			_ship.ConfigureMovementTrail(new Color(0.2f, 0.8f, 1f), _fadingTrails);
		}
		else if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key7)
		{
			_scenario = (int)key.Keycode - (int)Key.Key1;
			BuildRoute();
		}
		else if (key.Keycode is Key.Left or Key.Right)
		{
			var delta = key.Keycode == Key.Right ? 1 : -1;
			_scenario = (_scenario + delta + _scenarios.Length) % _scenarios.Length;
			BuildRoute();
		}
		else if (key.Keycode != Key.R)
			return;

		Restart();
		GetViewport().SetInputAsHandled();
	}

	private void Restart()
	{
		_elapsed = 0;
		_finished = false;
		_shotsFired = 0;
		_pacingPhase = "APPROACH";
		_bursts.Clear();
		_ship.ClearMovementTrail();
		_replayStep = 0;
		if (Current.ReplayStates is { } states)
		{
			_ship.Sync(states[0]);
			PlayReplaySteps(0);
			UpdateLabel();
			return;
		}
		_ship.Sync(State.FromShipInstance(
			ShipCatalog.CreateInstance("movement-lab-fighter", EType.Fighter), Coord.Zero));
		_ship.Position = Route[0];
		_flightBasis = _scenarios[_scenario].Headings?[0]
			?? Basis.LookingAt(-(Route[1] - Route[0]).Normalized(), Vector3.Up);
		_ship.Basis = _flightBasis;
		_ship.SetMovementTrailEmitting(true);
		UpdateLabel();
	}

	private void UpdateLabel()
	{
		_label.Text = "Movement replay lab | Left/Right: scenario | 1-7: original scenarios | Space: treatment | F: trail fade | S: sim trails | R: restart\n"
			+ $"{_scenario + 1}. {_scenarios[_scenario].Name} | "
			+ (Current.ReplayMoves is not null
				? "BATTLE REPLAY (slowed)"
				: IsPacingComparison
				? (_cinematic ? "VARIABLE PACING" : "UNIFORM PACING")
				: (_cinematic ? "CINEMATIC" : "DISCRETE"))
			+ (Current.ReplayMoves is not null
				? "\nActual battle movement animation; faint lines mark recorded cells."
				: IsPacingComparison
				? $"\n{_pacingPhase} | Firing pause: {FiringPause:0.00}s | Same route, shot and final pose."
				: "\nFaint lines mark recorded movement; ship facing is independent in scenarios 3-5.")
			+ (!_fadingTrails ? "\nTrail: persistent"
				: _simulationTrails ? "\nTrail: SIMULATION - full retained route"
				: "\nTrail: REPLAY - full fade over 2s");
	}

	private void PlayReplaySteps(float progress)
	{
		var moves = Current.ReplayMoves!;
		var states = Current.ReplayStates!;
		while (_replayStep < moves.Length && progress >= _replayStep)
		{
			var step = _replayStep++;
			var following = moves.Skip(step + 1).Cast<IAction>().ToArray();
			_ship.AnimatePoseTo(
				states[step + 1],
				Current.Segment,
				step + 2 < states.Length ? states[step + 2] : null,
				ReplayClipContext.ReversalPeak(states[step + 1], moves[step], following));
		}
	}

	private float PacingSegmentSeconds(int segment) =>
		!_cinematic ? Current.Segment
			: FireAt.Contains(segment + 1) || FireAt.Contains(segment) ? 0.36f : 0.18f;

	private float PacingProgress()
	{
		var remaining = _elapsed;
		for (var segment = 0; segment < Route.Length - 1; segment++)
		{
			var seconds = PacingSegmentSeconds(segment);
			if (remaining < seconds)
			{
				var weight = remaining / seconds;
				_pacingPhase = segment < FireAt[0] ? "APPROACH" : "DEPARTURE";
				if (_cinematic)
				{
					// Match cruise speed at the outer edge, but settle to rest at the shot.
					if (FireAt.Contains(segment + 1))
					{
						weight = 2f * weight - weight * weight;
						_pacingPhase = "SETTLE TO FIRE";
					}
					else if (FireAt.Contains(segment))
						weight *= weight;
				}
				return segment + weight;
			}
			remaining -= seconds;
			if (!FireAt.Contains(segment + 1))
				continue;
			if (remaining < FiringPause)
			{
				_pacingPhase = "FIRING BEAT";
				return segment + 1;
			}
			remaining -= FiringPause;
		}
		_pacingPhase = "COMPLETE";
		return Route.Length - 1;
	}

	// Discrete treatment holds at each firing cell for the battle impact pause.
	private float Progress()
	{
		if (IsPacingComparison)
			return PacingProgress();
		var moving = _elapsed;
		if (!_cinematic)
		{
			foreach (var cell in FireAt)
			{
				var arrival = cell * Current.Segment;
				if (moving < arrival)
					break;
				moving = Mathf.Max(arrival, moving - ImpactPauseSeconds);
			}
		}
		return Mathf.Min(moving / Current.Segment, Route.Length - 1);
	}

	private void Fire()
	{
		_bursts.PlayStingShot(_ship.Position - _bursts.Position,
			new Coord((int)TargetPosition.X / 2, (int)TargetPosition.Y / 2, (int)TargetPosition.Z / 2),
			new Coord(0, 1, 0));
		if (_target is null)
			return;
		var hit = _target.CreateTween();
		hit.TweenInterval(StingShotEffect.ImpactSeconds);
		hit.TweenProperty(_target, "scale", Vector3.One * 1.35f, 0.06f);
		hit.TweenProperty(_target, "scale", Vector3.One, 0.18f);
	}

	private Vector3 Sample(float progress)
	{
		var index = Mathf.Min((int)progress, Route.Length - 2);
		var t = Mathf.Clamp(progress - index, 0, 1);
		var start = Route[index];
		var end = Route[index + 1];
		if (!_cinematic)
			return start.Lerp(end, t);

		if (_scenario == 1)
		{
			var sample = ReplayPathSampling.SampleRoundedPath(
				Array.ConvertAll(ReversalPath, point => new System.Numerics.Vector3(point.X, point.Y, point.Z)),
				progress,
				0.25f);
			return new Vector3(sample.X, sample.Y, sample.Z);
		}

		if (progress < 0.5f || progress >= Route.Length - 1.5f)
			return start.Lerp(end, t);

		var corner = (int)(progress + 0.5f);
		var weight = progress - corner + 0.5f;
		var incoming = Route[corner - 1].Lerp(Route[corner], 0.5f);
		var outgoing = Route[corner].Lerp(Route[corner + 1], 0.5f);
		return incoming.Lerp(Route[corner], weight)
			.Lerp(Route[corner].Lerp(outgoing, weight), weight);
	}

	private void BuildRoute()
	{
		foreach (var child in _routeView.GetChildren())
			child.QueueFree();
		var lineMaterial = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.24f, 0.35f, 0.42f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		};
		var markerMaterial = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.55f, 0.7f, 0.75f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		};
		for (var i = 0; i < Route.Length; i++)
		{
			_routeView.AddChild(new MeshInstance3D
			{
				Position = Route[i],
				Mesh = new SphereMesh { Radius = 0.08f, Height = 0.16f, Material = markerMaterial },
			});
			if (i == 0)
				continue;

			var delta = Route[i] - Route[i - 1];
			var line = new MeshInstance3D
			{
				Position = (Route[i] + Route[i - 1]) * 0.5f,
				Mesh = new CylinderMesh
				{
					TopRadius = 0.012f,
					BottomRadius = 0.012f,
					Height = delta.Length(),
					Material = lineMaterial,
				},
				Quaternion = new Quaternion(Vector3.Up, delta.Normalized()),
			};
			_routeView.AddChild(line);
		}

		_target = null;
		if (FireAt.Length == 0)
			return;
		_target = new MeshInstance3D
		{
			Position = TargetPosition,
			Mesh = new BoxMesh
			{
				Size = Vector3.One * 0.8f,
				Material = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.25f, 0.2f) },
			},
		};
		_routeView.AddChild(_target);
	}

	private static Scenario[] CreateScenarios()
	{
		var forward = Basis.LookingAt(-Vector3.Right, Vector3.Up);
		var right = Basis.LookingAt(-Vector3.Forward, Vector3.Up);
		return
		[
			new("90-degree turns and level changes",
				[new(-5, -2, 4), new(-2, -2, 4), new(-2, 1, 4), new(-2, 1, 0),
					new(1, 1, 0), new(1, 4, 0), new(1, 4, -4), new(4, 4, -4)]),
			new("Back-and-forth reversal",
				[new(-5, -2, 2), new(-2, -2, 2), new(-2, 2, 2),
					new(-2, -2, 2), new(2, -2, 2)]),
			new("Recorded rolls while moving",
				[new(-5, 1, 0), new(-3, 1, 0), new(-1, 1, 0), new(1, 1, 0), new(3, 1, 0)],
				[forward, forward * new Basis(Vector3.Back, Mathf.Pi / 2f),
					forward * new Basis(Vector3.Back, Mathf.Pi),
					forward * new Basis(Vector3.Back, Mathf.Pi * 1.5f), forward]),
			new("Heading changes during movement",
				[new(-5, 1, 0), new(-3, 1, 0), new(-1, 1, 0), new(1, 1, 0), new(3, 1, 0)],
				[forward, forward, right, right, forward]),
			new("Lateral movement with fixed heading",
				[new(-4, 1, 3), new(-4, 1, 0), new(-1, 1, 0), new(-1, 1, -3), new(2, 1, -3)],
				[forward, forward, forward, forward, forward]),
			new("Firing while moving (battle speed)",
				[new(-6, 0, 2), new(-4, 0, 2), new(-2, 0, 2), new(0, 0, 2),
					new(2, 0, 2), new(4, 0, 2), new(6, 0, 2)],
				[forward, forward, forward, forward, forward, forward, forward],
				[2, 4], FiringSegmentSeconds),
			new("Approach / fire / depart timing",
				[new(-6, 0, 2), new(-4, 0, 2), new(-2, 0, 2), new(0, 0, 2),
					new(2, 0, 2), new(4, 0, 2), new(6, 0, 2)],
				[forward, forward, forward, forward, forward, forward, forward],
				[3], 0.32f),
			ReplayScenario("Forward / up / down / forward",
				ESpatialOrientation.Forward, ESpatialOrientation.Dorsal,
				ESpatialOrientation.Ventral, ESpatialOrientation.Forward),
			ReplayScenario("Forward / down / up / forward",
				ESpatialOrientation.Forward, ESpatialOrientation.Ventral,
				ESpatialOrientation.Dorsal, ESpatialOrientation.Forward),
			ReplayScenario("Forward / port / starboard / forward",
				ESpatialOrientation.Forward, ESpatialOrientation.Port,
				ESpatialOrientation.Starboard, ESpatialOrientation.Forward),
			ReplayScenario("Forward / starboard / port / forward",
				ESpatialOrientation.Forward, ESpatialOrientation.Starboard,
				ESpatialOrientation.Port, ESpatialOrientation.Forward),
			ReplayScenario("Forward / port / forward",
				ESpatialOrientation.Forward, ESpatialOrientation.Port, ESpatialOrientation.Forward),
			ReplayScenario("Forward / up / forward",
				ESpatialOrientation.Forward, ESpatialOrientation.Dorsal, ESpatialOrientation.Forward),
		];
	}

	private static Scenario ReplayScenario(string name, params ESpatialOrientation[] directions)
	{
		var start = State.FromShipInstance(
			ShipCatalog.CreateInstance("movement-lab-fighter", EType.Fighter),
			new Coord(-2, 0, 0), new Coord(1, 0, 0), Coord.Up);
		var replay = new ReplayState(new Dictionary<string, State> { [start.Id] = start });
		var moves = directions.Select(direction => new MoveStepAction(start.Id, direction)).ToArray();
		var states = new List<State> { start };
		foreach (var move in moves)
		{
			replay.ApplyMove(move);
			states.Add(replay.StateOf(start.Id).Clone());
		}

		return new Scenario(name, states.Select(state => WorldMapping.ToWorld(state.Position)).ToArray(),
			ReplayStates: states.ToArray(), ReplayMoves: moves);
	}
}
