using Godot;
using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Presentation.Graphics;

public partial class ShotRecoilEffect : Node3D
{
	private const double BrakeTurnSeconds = 0.28;
	internal static readonly string[] StyleNames = ["Heavy shove", "Twisting kick", "Double buck"];
	private Node3D _sway = null!;
	private Node3D _heading = null!;
	private Node3D _shake = null!;
	private RamChargeEffect _engines = null!;
	private Tween? _shakeTween;
	private Tween? _engineTween;
	private int _lastStyle = -1;

	internal Tween? Animation { get; private set; }
	public bool IsPlaying => Animation?.IsValid() == true && Animation.IsRunning();

	public void Attach(Node3D visual, Aabb bounds, Color engineColor)
	{
		_sway = new Node3D { Name = "Sway", Position = bounds.GetCenter() };
		AddChild(_sway);
		_heading = new Node3D { Name = "BrakingTurn" };
		_sway.AddChild(_heading);
		_shake = new Node3D { Name = "Shake" };
		_heading.AddChild(_shake);
		var content = new Node3D { Name = "Content", Position = -bounds.GetCenter() };
		_shake.AddChild(content);
		visual.Reparent(content, keepGlobalTransform: false);
		_engines = new RamChargeEffect { Name = "RecoveryEngines", Visible = false };
		visual.AddChild(_engines);
		// Hull width includes wings; keep the exhaust close to the aft nozzles.
		var engineBounds = new Aabb(
			new Vector3(bounds.GetCenter().X - bounds.Size.X * 0.2f, bounds.Position.Y,
				bounds.Position.Z - bounds.Size.Z * 0.15f),
			new Vector3(bounds.Size.X * 0.4f, bounds.Size.Y, bounds.Size.Z));
		_engines.Build(engineBounds, engineColor);
	}

	public int Play(ESpatialOrientation mount, double pace, int? style = null)
	{
		if (!double.IsFinite(pace) || pace <= 0)
			throw new ArgumentOutOfRangeException(nameof(pace));
		if (style is < 0 or > 2)
			throw new ArgumentOutOfRangeException(nameof(style));
		var frame = UnitFaceLocalGeometry.BrakingFrame(mount);
		var fore = new Vector3(frame.Fore.X, frame.Fore.Y, frame.Fore.Z);
		var shotBasis = new Basis(
			new Vector3(frame.Starboard.X, frame.Starboard.Y, frame.Starboard.Z),
			new Vector3(frame.Dorsal.X, frame.Dorsal.Y, frame.Dorsal.Z), fore);
		var shotRotation = shotBasis.GetRotationQuaternion();
		Stop();
		_lastStyle = style ?? (_lastStyle < 0
			? (int)(GD.Randi() % 3)
			: (_lastStyle + 1 + (int)(GD.Randi() % 2)) % 3);
		var speed = (0.9f + GD.Randf() * 0.2f) / (float)pace;
		var direction = GD.Randf() < 0.5f ? -1f : 1f;
		var roll = (0.8f + GD.Randf() * 0.4f) * direction;
		var yaw = (0.8f + GD.Randf() * 0.4f) * direction;
		var pitch = 0.85f + GD.Randf() * 0.3f;
		var kick = 0.9f + GD.Randf() * 0.2f;
		var turning = mount != ESpatialOrientation.Forward;
		Animation = CreateTween();
		Animation.SetSpeedScale(speed);

		PropertyTweener Move(float distance, double seconds) =>
			Animation.TweenProperty(this, "position", -fore * distance, seconds);

		PropertyTweener Sway(float x, float y, float z, double seconds)
		{
			var rotation = Basis.FromEuler(
				new Vector3(-z * pitch, y * yaw, x * roll) * (Mathf.Pi / 180)).GetRotationQuaternion();
			return Animation.Parallel().TweenProperty(
				_sway, "quaternion", (shotRotation * rotation * shotRotation.Inverse()).Normalized(), seconds);
		}

		void Brake(float distance)
		{
			if (!turning)
				return;
			Move(distance + 0.6f, BrakeTurnSeconds)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			Animation.Parallel().TweenProperty(_heading, "quaternion", shotRotation, 0.22)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		}

		double peak;
		double returnStart;
		double returnSeconds;
		switch (_lastStyle)
		{
			case 0:
				Move(3.3f * kick, 0.045).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Sway(5, 0, -32, 0.09).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Animation.TweenInterval(0.06);
				Brake(3.3f * kick);
				Move(-0.12f, 0.3).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
				Sway(-3, 0, 12, 0.3).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				Move(0, 0.22).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				Sway(2, 0, -4, 0.22).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				Animation.TweenProperty(_sway, "quaternion", Quaternion.Identity, 0.3)
					.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				(peak, returnStart, returnSeconds) = (0.045, 0.15, 0.3);
				break;
			case 1:
				Move(2.55f * kick, 0.04).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Sway(65, -22, -8, 0.12).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Animation.TweenInterval(0.04);
				Brake(2.55f * kick);
				Move(-0.1f, 0.28).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
				Sway(-30, 12, 4, 0.28).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				Move(0, 0.22).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				Sway(12, -5, -2, 0.22).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				Animation.TweenProperty(_sway, "quaternion", Quaternion.Identity, 0.3)
					.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				(peak, returnStart, returnSeconds) = (0.04, 0.16, 0.28);
				break;
			default:
				Move(1.65f * kick, 0.035).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Sway(8, -8, -12, 0.035).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Move(1.2f * kick, 0.055).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				Sway(-5, 5, 2, 0.055);
				Move(3.75f * kick, 0.035).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Sway(-24, 18, -28, 0.035).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
				Animation.TweenInterval(0.1);
				Brake(3.75f * kick);
				Move(-0.16f, 0.4).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
				Sway(-32, 10, 10, 0.4).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				Move(0, 0.25).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				Sway(16, -5, -4, 0.25).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				Animation.TweenProperty(_sway, "quaternion", Quaternion.Identity, 0.37)
					.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				(peak, returnStart, returnSeconds) = (0.125, 0.225, 0.4);
				break;
		}

		if (turning)
		{
			Animation.TweenProperty(_heading, "quaternion", Quaternion.Identity, 0.25)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			returnStart += BrakeTurnSeconds;
			peak = returnStart;
		}
		Animation.TweenCallback(Callable.From(ResetPose));
		PlayShake(speed);
		PlayEngines(speed, turning ? peak - 0.08 : 0.01, peak, returnStart, returnSeconds);
		return _lastStyle;
	}

	private void PlayShake(float speed)
	{
		_shakeTween = CreateTween();
		_shakeTween.SetSpeedScale(speed);
		_shakeTween.TweenProperty(_shake, "position", new Vector3(0, 0.13f, 0.16f), 0.025);
		_shakeTween.TweenProperty(_shake, "position", new Vector3(0, -0.12f, -0.14f), 0.04);
		_shakeTween.TweenProperty(_shake, "position", new Vector3(0, 0.08f, 0.09f), 0.045);
		_shakeTween.TweenProperty(_shake, "position", new Vector3(0, -0.04f, -0.05f), 0.05);
		_shakeTween.TweenProperty(_shake, "position", Vector3.Zero, 0.06);
	}

	private void PlayEngines(float speed, double ignition, double peak, double returnStart, double returnSeconds)
	{
		var full = (float)RamChargeEffect.RevealSeconds;
		_engineTween = CreateTween();
		_engineTween.SetSpeedScale(speed);
		_engineTween.TweenInterval(ignition);
		_engineTween.TweenCallback(Callable.From(() => _engines.Visible = true));
		_engineTween.TweenMethod(Callable.From<float>(_engines.SetCharge), 0f, full, peak - ignition)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		if (returnStart > peak)
			_engineTween.TweenInterval(returnStart - peak);
		_engineTween.TweenMethod(Callable.From<float>(_engines.SetCharge), full, full * 0.4f, returnSeconds)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		_engineTween.TweenMethod(Callable.From<float>(_engines.SetCharge), full * 0.4f, 0f, 0.22);
		_engineTween.TweenCallback(Callable.From(() => _engines.Visible = false));
	}

	private void ResetPose()
	{
		Position = Vector3.Zero;
		_sway.Quaternion = Quaternion.Identity;
		_heading.Quaternion = Quaternion.Identity;
		_shake.Position = Vector3.Zero;
		_engines.Visible = false;
		_engines.SetCharge(0);
	}

	public void Stop()
	{
		Animation?.Kill();
		Animation = null;
		_shakeTween?.Kill();
		_shakeTween = null;
		_engineTween?.Kill();
		_engineTween = null;
		ResetPose();
	}
}
