using Godot;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Dev;

public partial class LightningCannonPreview : Node3D
{
	private const float RepeatSeconds = 2.2f;
	private static readonly ESpatialOrientation[] Mounts =
	[
		ESpatialOrientation.Starboard, ESpatialOrientation.Port, ESpatialOrientation.Retro,
		ESpatialOrientation.Dorsal, ESpatialOrientation.Ventral, ESpatialOrientation.Forward,
	];
	private int _lineLength = 7;
	private int _recoilIndex;
	private int _mountIndex;
	private bool _randomizeRecoil = true;
	private bool _cycleMounts;
	private bool _enemy;
	private Color _engineColor;
	private float _timeUntilFire;
	private float _zoom = 0.75f;
	private bool _frozen;
	private LightningCannonEffect? _effect;
	private UnitView _ship = null!;
	private Label _status = null!;

	public override void _Ready()
	{
		_status = GetNode<Label>("UI/Status");
		_cycleMounts = OS.GetCmdlineUserArgs().Contains("--cycle-mounts");
		_enemy = OS.GetCmdlineUserArgs().Contains("--enemy");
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
		RebuildShip();
		Fire();
	}

	private void RebuildShip()
	{
		_ship?.QueueFree();
		_ship = new UnitView();
		AddChild(_ship);
		var state = State.FromShipInstance(
			ShipCatalog.CreateInstance("lightning-preview", EType.Fighter), Coord.Zero);
		state.CurrentShieldPoints.Fill(0);
		_engineColor = _enemy ? new Color(1f, 0.2f, 0.16f) : new Color(0.18f, 0.62f, 1f);
		_ship.Bind(state, _engineColor);
		_ship.Position = Vector3.Zero;
		_ship.SetReplayActive(true);
	}

	public override void _Process(double delta)
	{
		if (_frozen)
			return;
		_timeUntilFire -= (float)delta;
		if (_timeUntilFire > 0 || _ship.IsShotRecoilPlaying)
			return;
		if (_cycleMounts)
			_mountIndex = (_mountIndex + 1) % Mounts.Length;
		Fire();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton { Pressed: true } mouse)
			return;
		switch (mouse.ButtonIndex)
		{
			case MouseButton.WheelUp:
				_zoom = Mathf.Max(0.35f, _zoom * 0.85f);
				break;
			case MouseButton.WheelDown:
				_zoom = Mathf.Min(2.5f, _zoom / 0.85f);
				break;
			default:
				return;
		}
		UpdateStatus();
		GetViewport().SetInputAsHandled();
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;
		switch (key.Keycode)
		{
			case Key.Up:
				_lineLength = System.Math.Min(_lineLength + 1, 12);
				break;
			case Key.Down:
				_lineLength = System.Math.Max(_lineLength - 1, 1);
				break;
			case Key.Space:
				break;
			case Key.P:
				_frozen = !_frozen;
				if (_effect is not null && IsInstanceValid(_effect))
					_effect.ProcessMode = _frozen ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
				_ship.ProcessMode = _frozen ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
				UpdateStatus();
				GetViewport().SetInputAsHandled();
				return;
			case Key.Key1:
			case Key.Key2:
			case Key.Key3:
				_recoilIndex = (int)key.Keycode - (int)Key.Key1;
				_randomizeRecoil = false;
				break;
			case Key.R:
				_randomizeRecoil = !_randomizeRecoil;
				break;
			case Key.F:
				_mountIndex = (_mountIndex + 1) % Mounts.Length;
				break;
			case Key.C:
				_cycleMounts = !_cycleMounts;
				break;
			case Key.T:
				if (_ship.IsShotRecoilPlaying || _frozen)
					return;
				_enemy = !_enemy;
				RebuildShip();
				break;
			default:
				return;
		}
		UpdateStatus();
		Fire();
		GetViewport().SetInputAsHandled();
	}

	private void Fire()
	{
		if (_frozen || _ship.IsShotRecoilPlaying)
			return;
		var direction = _ship.Basis * UnitFaceLocalGeometry.OutwardNormal(Mounts[_mountIndex]);
		var up = Mathf.Abs(direction.Dot(_ship.Basis.Y)) > 0.9f ? _ship.Basis.Z : _ship.Basis.Y;
		_effect = LightningCannonEffect.FireAlongPath(
			this,
			[direction * 0.5f, direction * _lineLength * WorldMapping.CellSize],
			up,
			WorldMapping.CellSize);
		_recoilIndex = _ship.AnimateShotRecoil(
			Mounts[_mountIndex], _engineColor, style: _randomizeRecoil ? null : _recoilIndex);
		_timeUntilFire = RepeatSeconds;
		UpdateStatus();
	}

	private void UpdateStatus()
	{
		var camera = GetNode<Camera3D>("Camera3D");
		camera.Position = new Vector3(4f, 4f, 9f) * _zoom;
		camera.LookAt(Vector3.Zero);
		_status.Text =
			$"Lightning cannon | {Mounts[_mountIndex]} mount | {(_enemy ? "Enemy" : "Player")} engines | {ShotRecoilEffect.StyleNames[_recoilIndex]} ({(_randomizeRecoil ? "Mixed" : "Fixed")})\n" +
			"F: mount   C: cycle mounts   T: team (between shots)   R: mix styles   1/2/3: lock style\n" +
			"Mouse wheel: zoom   P: freeze/resume   Up/Down: line   Space: fire";
	}
}
