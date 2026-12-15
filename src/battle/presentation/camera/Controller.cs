using Godot;
using GrimSpace.Application;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Math.Camera;

namespace GrimSpace.Battle.Presentation.Camera;

public partial class Controller : Camera3D, ICameraRig
{
	public event Action? ManualInputStarted;
	public StringName HeldGestureModifierAction { get; set; } = "";
	public Func<Vector3, IReadOnlyList<Vector3>, int>? OverviewOcclusion { get; set; }
	public Func<IReadOnlyList<Rect2>>? CameraObstructions { get; set; }

	private static readonly OrbitLimits Limits = new(
		MinDistance: 8f,
		MaxDistance: 80f,
		MinPitch: Mathf.DegToRad(-89f),
		MaxPitch: Mathf.DegToRad(89f));

	private const float DefaultDistance = 22f;
	private const float PivotEpsilon = 0.01f;
	private const float MaxCorrectionShift = 28f;

	// Temporary trailer controls: O toggles a shot; P repeats it.
	private const double TrailerOrbitSeconds = 40d;
	private const float TrailerPitchWaveRadians = Mathf.Pi / 9f;
	private const double TrailerPitchWavesPerOrbit = 1.5d;
	private OrbitPose? _trailerStartPose;
	private double _trailerElapsed;
	private bool _trailerActive;

	private OrbitPose _pose;
	// Authoritative camera orientation; _pose.Yaw/Pitch mirror its view direction (see OrbitPose.AlignTo).
	private Quaternion _rotation = Quaternion.Identity;
	private bool _orbiting;
	private bool _flying;
	private Tween? _pivotTween;
	private Tween? _impactShakeTween;
	private Vector3 _impactShakeLocalOffset;
	private Vector3? _automationTarget;
	private Vector2 _cursorRestore;
	private Rect2 _cachedViewport;
	private Rect2 _cachedFramingArea;
	private IReadOnlyList<Rect2>? _cachedObstructions;

	public Vector3 Pivot => _pose.Pivot;
	public OrbitPose CurrentPose => _pose;
	public (Rect2 Area, Vector2 ViewportSize) FramingArea
	{
		get
		{
			var viewport = GetViewport().GetVisibleRect();
			return (GetFramingArea(viewport), viewport.Size);
		}
	}
	public float Distance => _pose.Distance;
	public float Yaw => _pose.Yaw;
	public float Pitch => _pose.Pitch;
	public bool IsAutomationActive => _trailerActive || _pivotTween is not null;
	public bool IsManualGestureActive => _orbiting || _flying;
	public bool IsPanning
	{
		get
		{
			if (GestureInputBlocked)
				return false;

			var (pan, vertical) = ReadPanInput();
			return pan != Vector2.Zero || vertical != 0f;
		}
	}
	public Vector3? AutomationTarget =>
		_trailerActive ? _trailerStartPose?.Pivot : _automationTarget;

	public void SetPivot(Vector3 pivot)
	{
		if (_trailerActive)
			return;

		CancelAutomation();
		_pose.Pivot = pivot;
		ApplyTransform();
	}

	public void SetFocus(Vector3 pivot, float distance, float yaw, float pitch)
	{
		if (_trailerActive)
			return;

		CancelAutomation();
		_pose.SetFocus(pivot, distance, yaw, pitch, Limits);
		_rotation = _pose.LevelRotation();
		_automationTarget = null;
		ApplyTransform();
	}

	public bool AreVisible(IReadOnlyList<Vector3> points, float margin) =>
		AreVisibleWithCurrentTransform(points, margin);

	public bool AreVisibleAtPivot(Vector3 pivot, IReadOnlyList<Vector3> points, float margin)
	{
		var savedPivot = _pose.Pivot;
		_pose.Pivot = pivot;
		ApplyTransform();
		var visible = AreVisibleWithCurrentTransform(points, margin);
		_pose.Pivot = savedPivot;
		ApplyTransform();
		return visible;
	}

	public bool TryCalculateCorrection(
		IReadOnlyList<Vector3> points,
		float margin,
		out Vector3 targetPivot)
	{
		targetPivot = _pose.Pivot;

		if (points.Count == 0)
			return false;

		if (AreVisibleWithCurrentTransform(points, margin))
			return false;

		var viewport = GetViewport().GetVisibleRect();
		var safeRect = SafeScreenRect(viewport, margin);
		var screenOffset = (safeRect.GetCenter() - viewport.GetCenter()) / viewport.Size;
		var verticalHalfSize = _pose.Distance * MathF.Tan(Mathf.DegToRad(Fov) * 0.5f);
		var basis = new Basis(_rotation);
		var target = ComputeCentroid(points)
			- basis.X * (screenOffset.X * 2f * verticalHalfSize * viewport.Size.X / viewport.Size.Y)
			+ basis.Y * (screenOffset.Y * 2f * verticalHalfSize);
		targetPivot = CapPivotShift(target);
		return (_pose.Pivot - targetPivot).LengthSquared() > PivotEpsilon * PivotEpsilon;
	}

	public void TweenPivotTo(Vector3 target)
	{
		var targetPose = _pose;
		targetPose.Pivot = target;
		TweenPivotTo(target, CameraTransition.Duration(_pose, targetPose));
	}

	public void TweenPivotTo(Vector3 target, float duration)
	{
		if (_trailerActive)
			return;

		CancelAutomation();

		if ((_pose.Pivot - target).LengthSquared() <= PivotEpsilon * PivotEpsilon)
			return;

		_automationTarget = target;
		_pivotTween = CreateTween();
		_pivotTween.TweenMethod(
			Callable.From<Vector3>(SetPivotInternal),
			_pose.Pivot,
			target,
			duration)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.Out);
		_pivotTween.Finished += OnPivotTweenFinished;
	}

	public void TweenFocusOn(Vector3 targetPivot, float targetDistance) =>
		TweenFocusOn(targetPivot, targetDistance, _pose.Yaw, _pose.Pitch);

	public OrbitPose? CalculateOverview(IReadOnlyList<Vector3> points, IReadOnlyList<Vector3> priorityPoints)
	{
		if (_trailerActive)
			return null;

		var viewport = GetViewport().GetVisibleRect();
		if (viewport.Size.X <= 0f || viewport.Size.Y <= 0f)
			throw new InvalidOperationException("Cannot frame battle overview with an empty viewport.");
		Rect2? usableScreen = null;
		if (CameraObstructions is not null)
		{
			var safeRect = GetFramingArea(viewport);
			usableScreen = new Rect2(
				(safeRect.Position - viewport.Position) / viewport.Size,
				safeRect.Size / viewport.Size);
		}
		var target = BattleCameraPoses.Overview(
			points, _pose, Fov, viewport.Size.X / viewport.Size.Y, Limits, priorityPoints, OverviewOcclusion,
			usableScreen);
		if (_pose.Pivot.DistanceSquaredTo(target.Pivot) <= PivotEpsilon * PivotEpsilon
			&& Mathf.Abs(_pose.Distance - target.Distance) <= PivotEpsilon
			&& Mathf.Abs(Mathf.AngleDifference(_pose.Yaw, target.Yaw)) <= 0.001f
			&& Mathf.Abs(_pose.Pitch - target.Pitch) <= 0.001f)
			return null;

		return target;
	}

	public void TweenFocusOn(
		Vector3 targetPivot,
		float targetDistance,
		float targetYaw,
		float targetPitch)
	{
		var targetPose = new OrbitPose
		{
			Pivot = targetPivot,
			Distance = targetDistance,
			Yaw = targetYaw,
			Pitch = targetPitch,
		};
		targetPose.Clamp(Limits);
		TweenFocusOn(
			targetPose.Pivot,
			targetPose.Distance,
			targetPose.Yaw,
			targetPose.Pitch,
			CameraTransition.Duration(_pose, targetPose));
	}

	public void TweenFocusOn(Vector3 targetPivot, float targetDistance, float duration) =>
		TweenFocusOn(targetPivot, targetDistance, _pose.Yaw, _pose.Pitch, duration);

	public void TweenFocusOn(
		Vector3 targetPivot,
		float targetDistance,
		float targetYaw,
		float targetPitch,
		float duration)
	{
		if (_trailerActive)
			return;

		CancelAutomation();

		var startPivot = _pose.Pivot;
		var startDistance = _pose.Distance;
		var startYaw = _pose.Yaw;
		var startPitch = _pose.Pitch;
		targetDistance = Mathf.Clamp(targetDistance, Limits.MinDistance, Limits.MaxDistance);
		targetPitch = Mathf.Clamp(targetPitch, Limits.MinPitch, Limits.MaxPitch);
		_automationTarget = targetPivot;

		_pivotTween = CreateTween();
		_pivotTween.TweenMethod(
			Callable.From<float>(BlendFocus),
			0f,
			1f,
			duration)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.Out);
		_pivotTween.Finished += OnPivotTweenFinished;

		void BlendFocus(float t)
		{
			_pose.Pivot = startPivot.Lerp(targetPivot, t);
			_pose.Distance = Mathf.Lerp(startDistance, targetDistance, t);
			_pose.Yaw = Mathf.LerpAngle(startYaw, targetYaw, t);
			_pose.Pitch = Mathf.Lerp(startPitch, targetPitch, t);
			_rotation = _pose.LevelRotation();
			ApplyTransform();
		}
	}

	public static (float Yaw, float Pitch) OrbitAnglesForDirection(Vector3 direction) =>
		OrbitPose.AnglesForDirection(direction, Limits);

	public void MovePivotToward(Vector3 target, float delta, float responseTime)
	{
		if (_trailerActive)
			return;

		if (responseTime <= 0f)
		{
			_pose.Pivot = target;
			ApplyTransform();
			return;
		}

		var t = Mathf.Clamp(delta / responseTime, 0f, 1f);
		_pose.Pivot += (target - _pose.Pivot) * t;
		ApplyTransform();
	}

	public void CancelAutomation()
	{
		// Director focus changes must not interrupt a repeatable trailer shot.
		if (_trailerActive)
			return;

		if (_pivotTween is not null)
		{
			_pivotTween.Kill();
			_pivotTween = null;
		}

		_automationTarget = null;
	}

	private const float ShakeMagnitude = 18f;
	private const float HullHitStrengthMultiplier = 1.32f;
	private const int LethalShakeDamageBonus = 10;
	private const float ShakeDamageReference = 28f;
	private const float MinShakeStrength = 0.35f * ShakeMagnitude;
	private const float MaxShakeStrength = 1f * ShakeMagnitude;
	private const float MaxShakeStrengthCap = 2.2f * ShakeMagnitude;
	private const float ShakeOffsetPerStrength = 0.028f;
	private const float ShakeDurationMagnitude = 2.4f;
	private const float ShakeDurationAtMinStrength = 0.42f;
	private const float ShakeDurationAtMaxStrength = 1f;
	private const float ShakeBeat1Seconds = 0.045f;
	private const float ShakeBeat2Seconds = 0.055f;
	private const float ShakeBeat3Seconds = 0.07f;
	private const float ShakeRecoilPrimaryWeight = 1f;
	private const float ShakeRecoilReboundWeight = 0.78f;
	private const float ShakeRecoilSettleWeight = 0.48f;
	private const float ShakeRecoilCrossWeight = 0.18f;

	public void PlayImpactShake(ImpactShakeScale scale)
	{
		if (_trailerActive || scale.TotalDamage <= 0)
			return;

		var effectiveDamage = scale.TotalDamage + (scale.TargetDied ? LethalShakeDamageBonus : 0);
		var strength = Mathf.Lerp(
			MinShakeStrength,
			MaxShakeStrength,
			Mathf.Clamp(effectiveDamage / ShakeDamageReference, 0f, 1f));
		if (scale.HullDamage > 0)
			strength *= HullHitStrengthMultiplier;
		strength = Mathf.Min(strength, MaxShakeStrengthCap);
		_impactShakeTween?.Kill();
		_impactShakeLocalOffset = Vector3.Zero;

		var maxOffset = ShakeOffsetPerStrength * strength;
		var strengthT = Mathf.InverseLerp(MinShakeStrength, MaxShakeStrengthCap, strength);
		var durationScale = ShakeDurationMagnitude * Mathf.Lerp(
			ShakeDurationAtMinStrength,
			ShakeDurationAtMaxStrength,
			strengthT);
		var recoilDirection = ResolveRecoilDirection(scale);
		var (beat1, beat2, beat3) = BuildShakeBeats(maxOffset, recoilDirection);
		_impactShakeTween = CreateTween();
		_impactShakeTween.TweenMethod(
			Callable.From<Vector3>(offset =>
			{
				_impactShakeLocalOffset = offset;
				ApplyTransform();
			}),
			beat1,
			beat2,
			ShakeBeat1Seconds * durationScale)
			.SetTrans(Tween.TransitionType.Sine)
			.SetEase(Tween.EaseType.Out);
		_impactShakeTween.TweenMethod(
			Callable.From<Vector3>(offset =>
			{
				_impactShakeLocalOffset = offset;
				ApplyTransform();
			}),
			beat2,
			beat3,
			ShakeBeat2Seconds * durationScale)
			.SetTrans(Tween.TransitionType.Sine)
			.SetEase(Tween.EaseType.InOut);
		_impactShakeTween.TweenMethod(
			Callable.From<Vector3>(offset =>
			{
				_impactShakeLocalOffset = offset;
				ApplyTransform();
			}),
			beat3,
			Vector3.Zero,
			ShakeBeat3Seconds * durationScale)
			.SetTrans(Tween.TransitionType.Sine)
			.SetEase(Tween.EaseType.Out);
		_impactShakeTween.Finished += () => _impactShakeTween = null;
	}

	private Vector3 ResolveRecoilDirection(ImpactShakeScale scale)
	{
		if (scale.RadialRecoilOriginWorld is { } origin)
		{
			ApplyTransform();
			var awayFromBlast = GlobalPosition - origin;
			if (awayFromBlast.LengthSquared() > 0.0001f)
				return awayFromBlast.Normalized();
		}

		return scale.WorldRecoilDirection;
	}

	private (Vector3 Beat1, Vector3 Beat2, Vector3 Beat3) BuildShakeBeats(
		float maxOffset,
		Vector3 worldRecoilDirection)
	{
		if (worldRecoilDirection.LengthSquared() < 0.0001f)
			return BuildOmnidirectionalShakeBeats(maxOffset);

		ApplyTransform();
		var basis = GlobalTransform.Basis;
		var planar = basis.X * worldRecoilDirection.Dot(basis.X)
			+ basis.Y * worldRecoilDirection.Dot(basis.Y);
		if (planar.LengthSquared() < 0.0001f)
			planar = basis.X;

		var primaryWorld = planar.Normalized();
		var crossWorld = primaryWorld.Cross(-basis.Z);
		if (crossWorld.LengthSquared() < 0.0001f)
			crossWorld = basis.Y;
		crossWorld = crossWorld.Normalized();

		var primary = WorldToCameraLocal(primaryWorld, basis);
		var cross = WorldToCameraLocal(crossWorld, basis);
		return (
			primary * (maxOffset * ShakeRecoilPrimaryWeight),
			primary * (-maxOffset * ShakeRecoilReboundWeight)
				+ cross * (maxOffset * ShakeRecoilCrossWeight),
			primary * (maxOffset * ShakeRecoilSettleWeight)
				+ cross * (-maxOffset * ShakeRecoilCrossWeight * 0.75f));
	}

	private static (Vector3 Beat1, Vector3 Beat2, Vector3 Beat3) BuildOmnidirectionalShakeBeats(
		float maxOffset) =>
		(
			new Vector3(maxOffset, 0f, 0f),
			new Vector3(-maxOffset * 0.72f, maxOffset * 0.38f, 0f),
			new Vector3(maxOffset * 0.42f, -maxOffset * 0.28f, 0f));

	private static Vector3 WorldToCameraLocal(Vector3 worldDirection, Basis cameraBasis) =>
		new(
			worldDirection.Dot(cameraBasis.X),
			worldDirection.Dot(cameraBasis.Y),
			worldDirection.Dot(cameraBasis.Z));

	public override void _Ready()
	{
		CullMask = PresentationLayers.World | PresentationLayers.Ux;

		_pose.Pivot = new Vector3(
			WorldMapping.CellSize * 4f,
			WorldMapping.CellSize * 4f,
			WorldMapping.CellSize * 4f);
		_pose = OrbitPose.FromOffset(_pose.Pivot, GlobalPosition, Limits);
		_pose.Distance = DefaultDistance;
		_rotation = _pose.LevelRotation();
		ApplyTransform();
	}

	public override void _Notification(int what)
	{
		if (what == NotificationWMWindowFocusOut)
			EndCameraGesture();
	}

	public override void _ExitTree() => EndCameraGesture();

	public override void _Process(double delta)
	{
		if (GestureInputBlocked || ManualInputSuppressed)
			return;

		var (flatPan, verticalPan) = ReadPanInput();
		if (flatPan == Vector2.Zero && verticalPan == 0f)
		{
			if (_trailerActive && _trailerStartPose is { } startPose)
			{
				_trailerElapsed = (_trailerElapsed + delta) % (TrailerOrbitSeconds * 2d);
				var phase = _trailerElapsed / TrailerOrbitSeconds * System.Math.Tau;
				_pose = startPose;
				_pose.Yaw += (float)phase;
				_pose.Pitch += TrailerPitchWaveRadians
					* (float)System.Math.Sin(phase * TrailerPitchWavesPerOrbit);
				_pose.Clamp(Limits);
				_rotation = _pose.LevelRotation();
				ApplyTransform();
			}

			return;
		}

		NotifyManualInput();
		var deltaF = (float)delta;
		var panSpeed = OrbitControls.KeyboardPanSpeed;
		if (flatPan != Vector2.Zero)
		{
			var basis = GlobalTransform.Basis;
			var axis = _flying ? -basis.Z : basis.Y;
			_pose.ViewPan(flatPan, basis.X, axis, panSpeed, deltaF);
		}

		if (verticalPan != 0f)
			_pose.VerticalPan(Mathf.Sign(verticalPan), panSpeed, deltaF);

		ApplyTransform();
	}

	private (Vector2 Pan, float Vertical) ReadPanInput()
	{
		var flatPan = Vector2.Zero;
		if (Input.IsActionPressed("battle_pan_up", true))
			flatPan.Y += 1f;
		if (Input.IsActionPressed("battle_pan_down", true))
			flatPan.Y -= 1f;
		if (Input.IsActionPressed("battle_pan_left", true))
			flatPan.X -= 1f;
		if (Input.IsActionPressed("battle_pan_right", true))
			flatPan.X += 1f;

		if (flatPan == Vector2.Zero
			&& !_trailerActive
			&& !IsManualGestureActive
			&& GameSettings.BattleMouseCameraPanEnabled
			&& !IsMouseOverUi())
			flatPan = MouseEdgePan();

		var verticalPan = 0f;
		if (Input.IsActionPressed("battle_pan_vertical_up", true))
			verticalPan += 1f;
		if (Input.IsActionPressed("battle_pan_vertical_down", true))
			verticalPan -= 1f;

		return (flatPan, verticalPan);
	}

	public override void _Input(InputEvent @event)
	{
		if (GestureInputBlocked || ManualInputSuppressed)
			return;

		if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.O or Key.P } shotKey
			&& !shotKey.ShiftPressed && !shotKey.CtrlPressed
			&& !shotKey.AltPressed && !shotKey.MetaPressed)
		{
			if (_trailerActive && shotKey.Keycode == Key.O)
				NotifyManualInput();
			else
				StartTrailerShot(shotKey.Keycode == Key.P);

			GetViewport().SetInputAsHandled();
			return;
		}

		@event = GameInputBindings.WithoutHeldActionModifiers(@event, HeldGestureModifierAction);
		switch (@event)
		{
			case InputEventMouseButton { Pressed: true } orbitStart
				when orbitStart.IsActionPressed("battle_camera_orbit", false, true):
				if (IsMouseOverUi() || IsManualGestureActive || IsHeldGestureModifierPressed())
					break;
				BeginCameraGesture(orbitStart.Position, orbiting: true);
				NotifyManualInput();
				GetViewport().SetInputAsHandled();
				break;

			case InputEventMouseButton orbitEnd
				when _orbiting && !orbitEnd.Pressed && orbitEnd.IsActionReleased("battle_camera_orbit", true):
				EndCameraGesture();
				GetViewport().SetInputAsHandled();
				break;

			case InputEventMouseButton { Pressed: true } flyStart
				when flyStart.IsActionPressed("battle_camera_pan", false, true):
				if (IsMouseOverUi() || IsManualGestureActive)
					break;
				BeginCameraGesture(flyStart.Position, orbiting: false);
				NotifyManualInput();
				GetViewport().SetInputAsHandled();
				break;

			case InputEventMouseButton flyEnd
				when _flying && !flyEnd.Pressed && flyEnd.IsActionReleased("battle_camera_pan", true):
				EndCameraGesture();
				GetViewport().SetInputAsHandled();
				break;

			case InputEvent zoomIn
				when zoomIn.IsPressed() && zoomIn.IsActionPressed("battle_zoom_in", false, true):
				if (IsMouseOverUi())
					break;
				NotifyManualInput();
				_pose.Zoom(-OrbitControls.ZoomStep, Limits);
				ApplyTransform();
				GetViewport().SetInputAsHandled();
				break;

			case InputEvent zoomOut
				when zoomOut.IsPressed() && zoomOut.IsActionPressed("battle_zoom_out", false, true):
				if (IsMouseOverUi())
					break;
				NotifyManualInput();
				_pose.Zoom(OrbitControls.ZoomStep, Limits);
				ApplyTransform();
				GetViewport().SetInputAsHandled();
				break;

			case InputEventMouseMotion motion when IsManualGestureActive:
			{
				NotifyManualInput();
				var delta = OrbitControls.ApplyOrbitInversion(
					motion.Relative,
					GameSettings.InvertHorizontalCameraMovement,
					GameSettings.InvertVerticalCameraMovement);

				var sensitivity = GameSettings.BattleCameraSensitivity;
				if (_flying)
					_rotation = _pose.FreeLook(_rotation, delta, sensitivity);
				else if (delta != Vector2.Zero)
				{
					_pose.Orbit(delta,
						sensitivity * (OrbitControls.OrbitSensitivity / OrbitControls.FreeLookSensitivity), Limits);
					_rotation = _pose.LevelRotation();
				}

				ApplyTransform();
				GetViewport().SetInputAsHandled();
				break;
			}

		}
	}

	public bool GestureInputBlocked { get; private set; }

	/// <summary>Ignores player camera input without cancelling a scripted shot.</summary>
	public bool ManualInputSuppressed { get; set; }

	public void SetGestureInputBlocked(bool blocked)
	{
		GestureInputBlocked = blocked;
		if (!blocked)
			return;

		EndCameraGesture();
		_trailerActive = false;
		CancelAutomation();
	}

	private void StartTrailerShot(bool repeat)
	{
		NotifyManualInput();
		if (!repeat || _trailerStartPose is null)
			_trailerStartPose = _pose;

		_pose = _trailerStartPose.Value;
		_rotation = _pose.LevelRotation();
		_trailerElapsed = 0d;
		EndCameraGesture();
		_impactShakeTween?.Kill();
		_impactShakeTween = null;
		_impactShakeLocalOffset = Vector3.Zero;
		_trailerActive = true;
		ApplyTransform();
	}

	private void BeginCameraGesture(Vector2 cursor, bool orbiting)
	{
		_orbiting = orbiting;
		_flying = !orbiting;
		_cursorRestore = cursor;
		Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	private void EndCameraGesture()
	{
		if (!IsManualGestureActive)
			return;

		_orbiting = false;
		_flying = false;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		GetViewport().WarpMouse(_cursorRestore);
	}

	private void SetPivotInternal(Vector3 pivot)
	{
		_pose.Pivot = pivot;
		ApplyTransform();
	}

	private void OnPivotTweenFinished()
	{
		_pivotTween = null;
		_automationTarget = null;
	}

	private void NotifyManualInput()
	{
		_trailerActive = false;
		CancelAutomation();
		ManualInputStarted?.Invoke();
	}

	private bool IsMouseOverUi() => GetViewport().GuiGetHoveredControl() is not null;

	/// <summary>
	/// macOS maps Ctrl+LMB to RMB; while the isolate modifier is held, leave that click for move pick.
	/// </summary>
	private bool IsHeldGestureModifierPressed() =>
		!HeldGestureModifierAction.IsEmpty && Input.IsActionPressed(HeldGestureModifierAction);

	private Vector2 MouseEdgePan()
	{
		var viewportRect = GetViewport().GetVisibleRect();
		var mousePosition = GetViewport().GetMousePosition();
		var pan = Vector2.Zero;

		if (mousePosition.X <= viewportRect.Position.X + OrbitControls.MousePanEdgeMargin)
			pan.X -= 1f;
		else if (mousePosition.X >= viewportRect.End.X - OrbitControls.MousePanEdgeMargin)
			pan.X += 1f;

		if (mousePosition.Y <= viewportRect.Position.Y + OrbitControls.MousePanEdgeMargin)
			pan.Y += 1f;
		else if (mousePosition.Y >= viewportRect.End.Y - OrbitControls.MousePanEdgeMargin)
			pan.Y -= 1f;

		return pan;
	}

	private bool AreVisibleWithCurrentTransform(IReadOnlyList<Vector3> points, float margin)
	{
		if (points.Count == 0)
			return true;

		ArgumentOutOfRangeException.ThrowIfNegative(margin);

		if (margin >= 0.5f)
			throw new ArgumentOutOfRangeException(
				nameof(margin),
				"Viewport margin must be below 0.5.");

		var viewportRect = GetViewport().GetVisibleRect();
		var safeRect = SafeScreenRect(viewportRect, margin);

		foreach (var worldPoint in points)
		{
			if (IsPositionBehind(worldPoint))
				return false;

			var screenPoint = UnprojectPosition(worldPoint);

			if (!safeRect.HasPoint(screenPoint))
				return false;
		}

		return true;
	}

	private Rect2 SafeScreenRect(Rect2 viewport, float margin)
	{
		var available = GetFramingArea(viewport);
		var inset = available.Size * margin;
		return new Rect2(available.Position + inset, available.Size - inset * 2f);
	}

	private Rect2 GetFramingArea(Rect2 viewport)
	{
		if (CameraObstructions is null)
			return viewport;
		var obstructions = CameraObstructions();
		if (_cachedObstructions is null || _cachedViewport != viewport
			|| !_cachedObstructions.SequenceEqual(obstructions))
		{
			_cachedFramingArea = BattleCameraPoses.UnobstructedScreen(viewport, obstructions);
			_cachedViewport = viewport;
			_cachedObstructions = obstructions.ToArray();
		}
		return _cachedFramingArea;
	}

	private Vector3 ComputeCentroid(IReadOnlyList<Vector3> points)
	{
		if (points.Count == 1)
			return points[0];

		var sum = Vector3.Zero;
		foreach (var point in points)
			sum += point;

		return sum / points.Count;
	}

	private Vector3 CapPivotShift(Vector3 desiredPivot)
	{
		var offset = desiredPivot - _pose.Pivot;
		var length = offset.Length();
		if (length <= MaxCorrectionShift || length < 0.001f)
			return desiredPivot;

		return _pose.Pivot + offset / length * MaxCorrectionShift;
	}

	private void ApplyTransform()
	{
		GlobalTransform = new Transform3D(new Basis(_rotation), _pose.CameraPosition());
		if (_impactShakeLocalOffset.LengthSquared() > 0.000001f)
			GlobalPosition += GlobalTransform.Basis * _impactShakeLocalOffset;
	}
}
