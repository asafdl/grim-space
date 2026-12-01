using Godot;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Camera;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Dev;

public partial class LightningCannonPreview : Node3D
{
	private const float RepeatSeconds = 2.2f;
	private const float CinematicSpeed = 0.15f;
	private const double RecoveryRampSeconds = 0.4;
	private static readonly Rect2 CloseupSafeArea = new(0.1f, 0.226f, 0.8f, 0.688f);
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
	private bool _cinematic;
	private bool _slowMotion = true;
	private bool _wideOnly;
	private Camera3D _camera = null!;
	private UnitView? _target;
	private Tween? _shotSequence;
	private OrbitPose _widePose;
	private Node3D _shipVisual = null!;
	private bool _closeupActive;
	private bool _framingFailed;
	private int _closeupFrames;
	private Tween[] _recoilTweens = [];
	private float _shotPlaybackSpeed = 1f;

	public override void _Ready()
	{
		_status = GetNode<Label>("UI/Status");
		_camera = GetNode<Camera3D>("Camera3D");
		_cinematic = OS.GetCmdlineUserArgs().Contains("--cinematic");
		if (_cinematic)
		{
			_mountIndex = Array.IndexOf(Mounts, ESpatialOrientation.Forward);
			_lineLength = 6;
		}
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
		var shipState = State.FromShipInstance(
			ShipCatalog.CreateInstance("lightning-preview", EType.Fighter), Coord.Zero);
		shipState.CurrentShieldPoints.Fill(0);
		_engineColor = _enemy ? new Color(1f, 0.2f, 0.16f) : new Color(0.18f, 0.62f, 1f);
		_ship.Bind(shipState, _engineColor);
		_shipVisual = _ship.FindChild("VisualRoot", true, false) as Node3D
			?? throw new InvalidOperationException("Shot preview requires a ship visual root.");
		_ship.Position = Vector3.Zero;
		_ship.SetReplayActive(true);
	}

	public override void _Process(double delta)
	{
		if (_frozen)
			return;
		if (_cinematic && _effect is not null && IsInstanceValid(_effect))
			_effect._Process(delta * _shotPlaybackSpeed);
		if (_closeupActive)
			CheckCloseupFraming();
		_timeUntilFire -= (float)delta;
		if (_timeUntilFire > 0 || _ship.IsShotRecoilPlaying || _shotSequence is not null)
			return;
		if (_cycleMounts)
			_mountIndex = (_mountIndex + 1) % Mounts.Length;
		Fire();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_cinematic || @event is not InputEventMouseButton { Pressed: true } mouse)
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
					_effect.ProcessMode = _frozen || _cinematic ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
				_ship.ProcessMode = _frozen ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
				if (_frozen)
					_shotSequence?.Pause();
				else
					_shotSequence?.Play();
				if (_target is not null)
					_target.ProcessMode = _frozen ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
				UpdateStatus();
				GetViewport().SetInputAsHandled();
				return;
			case Key.S when _cinematic:
				_slowMotion = !_slowMotion;
				break;
			case Key.V when _cinematic:
				_wideOnly = !_wideOnly;
				break;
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
				if (_ship.IsShotRecoilPlaying || _frozen || _shotSequence is not null)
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
		if (_frozen || _ship.IsShotRecoilPlaying || _shotSequence is not null)
			return;
		if (_cinematic)
		{
			PlayCinematic();
			return;
		}
		FireShot(1f, Mounts[_mountIndex], _lineLength);
		_timeUntilFire = RepeatSeconds;
		UpdateStatus();
	}

	private void FireShot(float speed, ESpatialOrientation mount, int lineLength)
	{
		var direction = _ship.Basis * UnitFaceLocalGeometry.OutwardNormal(mount);
		var up = Mathf.Abs(direction.Dot(_ship.Basis.Y)) > 0.9f ? _ship.Basis.Z : _ship.Basis.Y;
		_effect = LightningCannonEffect.FireAlongPath(
			this,
			[direction * 0.5f, direction * lineLength * WorldMapping.CellSize],
			up,
			WorldMapping.CellSize,
			speed: _cinematic ? 1f : speed);
		if (_cinematic)
		{
			_shotPlaybackSpeed = speed;
			_effect.ProcessMode = ProcessModeEnum.Disabled;
		}
		var existingTweens = _cinematic ? GetTree().GetProcessedTweens().ToHashSet() : null;
		_recoilIndex = _ship.AnimateShotRecoil(
			mount, _engineColor, pace: 1d / speed,
			style: _randomizeRecoil ? null : _recoilIndex);
		if (existingTweens is not null)
			_recoilTweens = GetTree().GetProcessedTweens().Where(tween => !existingTweens.Contains(tween)).ToArray();
		UpdateStatus();
	}

	private void PlayCinematic()
	{
		_framingFailed = false;
		_closeupFrames = 0;
		var direction = _ship.Basis * UnitFaceLocalGeometry.OutwardNormal(Mounts[_mountIndex]);
		var target = direction * _lineLength * WorldMapping.CellSize;
		_target?.QueueFree();
		_target = new UnitView();
		AddChild(_target);
		var targetState = State.FromShipInstance(
			ShipCatalog.CreateInstance("cinematic-target", EType.Fighter), Coord.Zero);
		targetState.CurrentShieldPoints.Fill(0);
		_target.Bind(targetState, new Color(1f, 0.2f, 0.16f));
		_target.Position = target;
		_widePose = new OrbitPose
		{
			Pivot = target * 0.5f,
			Distance = 32f,
			Yaw = Mathf.Atan2(-direction.X, -direction.Z) + 0.65f,
			Pitch = 0.4f,
		};
		ApplyCameraPose(_widePose);
		var shot = CloseupPose(Mounts[_mountIndex], target);
		if (!_wideOnly && shot is null)
			GD.PushWarning($"No cinematic framing fits the {Mounts[_mountIndex]} mount; showing the wide shot.");
		var close = _wideOnly ? _widePose : shot ?? _widePose;
		var speed = _slowMotion ? CinematicSpeed : 1f;
		var mount = Mounts[_mountIndex];
		var lineLength = _lineLength;
		var checkCloseup = !_wideOnly && shot is not null;
		ulong firedAt = 0;
		ulong impactAt = 0;
		_shotSequence = CreateTween();
		_shotSequence.TweenInterval(0.5);
		_shotSequence.TweenMethod(Callable.From<float>(t => BlendCamera(_widePose, close, t)), 0f, 1f, 0.65)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		_shotSequence.TweenCallback(Callable.From(() => _closeupActive = checkCloseup));
		_shotSequence.TweenInterval(0.12);
		_shotSequence.TweenCallback(Callable.From(() =>
		{
			FireShot(speed, mount, lineLength);
			firedAt = Time.GetTicksMsec();
		}));
		_shotSequence.TweenInterval(LightningCannonEffect.StrikeSeconds / speed);
		_shotSequence.TweenCallback(Callable.From(() =>
		{
			impactAt = Time.GetTicksMsec();
			_target.PlayImpactSparks(0, 12, lightning: true, mount);
			_target.PlayDamagePopup(0, 12);
			_target.PlayDeathExplosion();
			GD.Print("Cinematic target destroyed: playing the standard ship death effect.");
			GD.Print($"Lightning reveal: {(Time.GetTicksMsec() - firedAt) / 1000d:0.00}s "
				+ $"(expected {LightningCannonEffect.StrikeSeconds / speed:0.00}s).");
		}));
		_shotSequence.TweenMethod(Callable.From<float>(playbackSpeed =>
		{
			_shotPlaybackSpeed = playbackSpeed;
			foreach (var tween in _recoilTweens)
				if (tween.IsValid())
					tween.SetSpeedScale(playbackSpeed);
		}), speed, 1f, RecoveryRampSeconds)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		_shotSequence.TweenCallback(Callable.From(() =>
			GD.Print($"Shot playback restored to 1x in {(Time.GetTicksMsec() - impactAt) / 1000d:0.00}s after impact.")));
		_shotSequence.TweenCallback(Callable.From(() =>
		{
			if (_ship.WaitForShotRecovery(ReturnToWide))
				_shotSequence = null;
			else
				ReturnToWide();
		}));
		UpdateStatus();
		GD.Print($"Cinematic shot preview: {mount}, speed {speed:0.00}x, {(_wideOnly ? "wide" : "shoulder")} camera, distance {close.Distance:0.0}.");

		void ReturnToWide()
		{
			_closeupActive = false;
			if (checkCloseup)
				GD.Print($"Close-up framing: {_closeupFrames} frames checked, {(_framingFailed ? "FAILED" : "hull stayed inside safe area")}. "
					+ $"Post-impact recovery: {(Time.GetTicksMsec() - impactAt) / 1000d:0.00}s.");
			_shotSequence = CreateTween();
			_shotSequence.TweenMethod(Callable.From<float>(t => BlendCamera(close, _widePose, t)), 0f, 1f, 0.65)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			_shotSequence.TweenCallback(Callable.From(() =>
			{
				_shotSequence = null;
				_timeUntilFire = RepeatSeconds;
			}));
		}
	}

	private OrbitPose? CloseupPose(ESpatialOrientation mount, Vector3 target)
	{
		// Lab-only envelope for the existing recoil's kick, braking, rotations, and shake.
		var hull = _ship.HullBounds;
		var radius = hull.Size.Length() * 0.5f + 0.22f;
		var sphere = new Aabb(hull.GetCenter() - Vector3.One * radius, Vector3.One * (radius * 2f));
		var fore = UnitFaceLocalGeometry.OutwardNormal(mount);
		var recoilDistance = 3.75f * 1.1f + (mount == ESpatialOrientation.Forward ? 0f : 0.6f);
		var bounds = _ship.GlobalTransform * sphere.Merge(new Aabb(sphere.Position - fore * recoilDistance, sphere.Size))
			.Merge(new Aabb(sphere.Position + fore * 0.16f, sphere.Size));
		var points = Enumerable.Range(0, 8).Select(bounds.GetEndpoint).Append(target).ToArray();
		var firing = _ship.Basis * fore;
		var up = _ship.Basis.Y;
		if (MathF.Abs(up.Dot(firing)) > 0.99f)
			up = -_ship.Basis.Z;
		var side = firing.Cross(up).Normalized();
		var viewport = GetViewport().GetVisibleRect().Size;
		OrbitPose? best = null;
		var bestTravel = float.PositiveInfinity;
		foreach (var shoulder in new[] { 1f, -1f })
		{
			var camera = _ship.GlobalPosition - firing * 8f + side * (3.5f * shoulder) + up * 2f;
			var pivot = _ship.GlobalPosition + firing * 6f;
			var offset = camera - pivot;
			var direction = offset.Normalized();
			var candidate = FitCloseup(points, new OrbitPose
			{
				Pivot = pivot,
				Distance = offset.Length(),
				Yaw = MathF.Atan2(direction.X, direction.Z),
				Pitch = MathF.Asin(direction.Y),
			}, _camera.Fov, viewport.X / viewport.Y);
			if (candidate.Distance >= _widePose.Distance || MathF.Abs(candidate.Pitch) > 1.55f)
				continue;
			var travel = _widePose.CameraPosition().DistanceSquaredTo(candidate.CameraPosition());
			if (travel >= bestTravel)
				continue;
			best = candidate;
			bestTravel = travel;
		}
		return best;
	}

	private static OrbitPose FitCloseup(
		IReadOnlyList<Vector3> points, OrbitPose pose, float verticalFovDegrees, float aspect)
	{
		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right).Normalized();
		var verticalTan = MathF.Tan(Mathf.DegToRad(verticalFovDegrees) * 0.5f);
		var left = (2f * CloseupSafeArea.Position.X - 1f) * verticalTan * aspect;
		var rightEdge = (2f * CloseupSafeArea.End.X - 1f) * verticalTan * aspect;
		var bottom = (1f - 2f * CloseupSafeArea.End.Y) * verticalTan;
		var top = (1f - 2f * CloseupSafeArea.Position.Y) * verticalTan;
		var min = points[0];
		var max = points[0];
		foreach (var point in points)
		{
			min = min.Min(point);
			max = max.Max(point);
		}
		var midpoint = (min + max) * 0.5f;
		var distance = pose.Distance;
		foreach (var a in points)
		{
			var relativeA = a - midpoint;
			var depthA = relativeA.Dot(direction);
			distance = MathF.Max(distance, depthA + 0.001f);
			foreach (var b in points)
			{
				var relativeB = b - midpoint;
				var depthB = relativeB.Dot(direction);
				distance = MathF.Max(distance,
					(relativeA.Dot(right) - relativeB.Dot(right) + 2f
						+ rightEdge * depthA - left * depthB) / (rightEdge - left));
				distance = MathF.Max(distance,
					(relativeA.Dot(up) - relativeB.Dot(up) + 2f
						+ top * depthA - bottom * depthB) / (top - bottom));
			}
		}
		var minX = float.NegativeInfinity;
		var maxX = float.PositiveInfinity;
		var minY = float.NegativeInfinity;
		var maxY = float.PositiveInfinity;
		foreach (var point in points)
		{
			var relative = point - midpoint;
			var depth = distance - relative.Dot(direction);
			var x = relative.Dot(right);
			var y = relative.Dot(up);
			minX = MathF.Max(minX, x + 1f - rightEdge * depth);
			maxX = MathF.Min(maxX, x - 1f - left * depth);
			minY = MathF.Max(minY, y + 1f - top * depth);
			maxY = MathF.Min(maxY, y - 1f - bottom * depth);
		}
		pose.Pivot = midpoint + right * ((minX + maxX) * 0.5f) + up * ((minY + maxY) * 0.5f);
		pose.Distance = distance;
		return pose;
	}

	private void CheckCloseupFraming()
	{
		_closeupFrames++;
		if (_framingFailed)
			return;
		var viewport = GetViewport().GetVisibleRect().Size;
		var safe = new Rect2(viewport * CloseupSafeArea.Position, viewport * CloseupSafeArea.Size);
		for (var i = 0; i < 8; i++)
		{
			var corner = _shipVisual.GlobalTransform * _ship.HullBounds.GetEndpoint(i);
			if (!_camera.IsPositionBehind(corner) && safe.HasPoint(_camera.UnprojectPosition(corner)))
				continue;
			_framingFailed = true;
			GD.PushError("Cinematic preview: recoil moved the rendered hull outside the close-up safe area.");
			break;
		}
	}

	private void BlendCamera(OrbitPose from, OrbitPose to, float t) =>
		ApplyCameraPose(new OrbitPose
		{
			Pivot = from.Pivot.Lerp(to.Pivot, t),
			Distance = Mathf.Lerp(from.Distance, to.Distance, t),
			Yaw = Mathf.LerpAngle(from.Yaw, to.Yaw, t),
			Pitch = Mathf.Lerp(from.Pitch, to.Pitch, t),
		});

	private void ApplyCameraPose(OrbitPose pose) =>
		_camera.Transform = new Transform3D(new Basis(pose.LevelRotation()), pose.CameraPosition());

	public override void _ExitTree() => _shotSequence?.Kill();

	private void UpdateStatus()
	{
		if (!_cinematic)
		{
			_camera.Position = new Vector3(4f, 4f, 9f) * _zoom;
			_camera.LookAt(Vector3.Zero);
		}
		if (_cinematic)
		{
			_status.Text = $"Cinematic shot lab | {Mounts[_mountIndex]} mount | "
				+ $"{(_slowMotion ? $"{CinematicSpeed:0.00}x shot, ramp to 1.0x on impact" : "1.0x normal speed")} | {(_wideOnly ? "Wide camera" : "Shoulder camera")}\n"
				+ "S: toggle slow motion   V: compare wide/shoulder   F: mount   P: freeze/resume\n"
				+ "Space: replay   Up/Down: target distance   Changes apply on the next shot";
			return;
		}
		_status.Text =
			$"Lightning cannon | {Mounts[_mountIndex]} mount | {(_enemy ? "Enemy" : "Player")} engines | {ShotRecoilEffect.StyleNames[_recoilIndex]} ({(_randomizeRecoil ? "Mixed" : "Fixed")})\n" +
			"F: mount   C: cycle mounts   T: team (between shots)   R: mix styles   1/2/3: lock style\n" +
			"Mouse wheel: zoom   P: freeze/resume   Up/Down: line   Space: fire";
	}
}
