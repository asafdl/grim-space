using Godot;

namespace GrimSpace.Battle.Presentation.Graphics;

public partial class HighVelocityRodEffect : Node3D
{
	internal const string ScenePath = "res://assets/vfx/high_velocity_rod.tscn";
	public const double ChargeSeconds = 1;
	public const double RevealSeconds = 0.01;
	public const double FadeSeconds = 0.25;
	public const double ImpactSeconds = ChargeSeconds + RevealSeconds;
	public float ShaftLength { get; set; } = 3.24f;
	private static PackedScene? _scene;
	private Tween? _animation;
	private Tween? _pingAnimation;
	private double _speed = 1;
	private AudioStreamPlayer3D? _fireSound;
	private Sprite3D _ping = null!;
	private MeshInstance3D[] _rodMeshes = [];
	private MeshInstance3D _flare = null!;
	private StandardMaterial3D _flareMaterial = null!;

	public static HighVelocityRodEffect Create(float shaftLength = 3.24f)
	{
		_scene ??= GD.Load<PackedScene>(ScenePath)
			?? throw new InvalidOperationException($"Could not load rod scene '{ScenePath}'.");
		var effect = _scene.Instantiate<HighVelocityRodEffect>();
		effect.ShaftLength = shaftLength;
		return effect;
	}

	public override void _Ready()
	{
		if (!float.IsFinite(ShaftLength) || ShaftLength <= 0f)
			throw new ArgumentOutOfRangeException(nameof(ShaftLength), "Rod length must be finite and positive.");

		_rodMeshes = [GetNode<MeshInstance3D>("DarkStrokes"), GetNode<MeshInstance3D>("LightStrokes")];
		_flare = GetNode<MeshInstance3D>("Flare");
		_flareMaterial = _flare.Mesh?.SurfaceGetMaterial(0) as StandardMaterial3D
			?? throw new InvalidOperationException($"Rod scene '{ScenePath}' has no flare material.");
		_ping = GetNode<Sprite3D>("RodPing");
		foreach (var mesh in _rodMeshes)
		{
			mesh.SetInstanceShaderParameter("shaft_length", ShaftLength);
			var bounds = mesh.GetAabb();
			var stretch = ShaftLength / 3.24f;
			var scale = new Vector3(stretch, 1f, 1f);
			// Shader fitting changes the bounds and tube orientation without rebuilding the mesh.
			mesh.CustomAabb = new Aabb(bounds.Position * scale, bounds.Size * scale)
				.Grow(0.012f * (stretch + 1f));
		}
	}

	public void ShowPing()
	{
		var camera = GetViewport().GetCamera3D()
			?? throw new InvalidOperationException("Rod PING requires an active camera.");
		_pingAnimation?.Kill();
		_ping.GlobalPosition = ToGlobal(Vector3.Left * ShaftLength * 0.5f)
			+ camera.GlobalBasis.Y * 0.65f;
		_ping.Scale = Vector3.One * 0.75f;
		_ping.Modulate = Colors.White;
		_ping.Visible = true;
		_pingAnimation = _ping.CreateTween();
		_pingAnimation.SetSpeedScale((float)_speed);
		_pingAnimation.TweenProperty(_ping, "scale", Vector3.One, 0.08)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		_pingAnimation.TweenInterval(0.25);
		_pingAnimation.TweenProperty(_ping, "modulate", Colors.Transparent, 0.3);
	}

	public void SetFlareGlow(float strength)
	{
		var color = new Color("#ff7828");
		var brightness = Mathf.Lerp(0.35f, 4f, Mathf.Clamp(strength, 0, 1));
		_flareMaterial.AlbedoColor = new Color(color.R * brightness, color.G * brightness, color.B * brightness);
	}

	public void SetRodReveal(float progress)
	{
		foreach (var mesh in _rodMeshes)
			mesh.SetInstanceShaderParameter("reveal", Mathf.Clamp(progress, 0, 1));
	}

	public void Play(double speed = 1)
	{
		_speed = speed;
		_animation?.Kill();
		SetRodReveal(0);
		SetFlareGlow(0);
		_animation = CreateTween();
		_animation.SetSpeedScale((float)speed);
		_animation.TweenMethod(Callable.From<float>(SetFlareGlow), 0f, 1f, ChargeSeconds)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		_animation.TweenCallback(Callable.From(() =>
			_fireSound = PresentationSfx.PlayWorldOneShot(this, Vector3.Zero, PresentationSfx.HighVelocityRodFirePath)));
		_animation.TweenCallback(Callable.From(ShowPing));
		_animation.TweenMethod(Callable.From<float>(SetRodReveal), 0f, 1f, RevealSeconds);
		_animation.TweenMethod(Callable.From<float>(SetFlareGlow), 1f, 0f, FadeSeconds);
		_animation.TweenCallback(Callable.From(() =>
		{
			foreach (var mesh in _rodMeshes)
				mesh.Visible = false;
			_flare.Visible = false;
		}));
		_animation.TweenInterval(0.45);
		_animation.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_fireSound) && _fireSound!.Playing)
				_fireSound.Finished += QueueFree;
			else
				QueueFree();
		}));
	}

	public void Cancel()
	{
		_animation?.Kill();
		Visible = false;
		QueueFree();
	}

	public override void _ExitTree()
	{
		_animation?.Kill();
		_pingAnimation?.Kill();
	}
}
