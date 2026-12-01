using Godot;

namespace GrimSpace.Battle.Presentation.Graphics;

public partial class StingShotEffect : Node3D
{
	public const double ImpactSeconds = 0.05;
	public const double FadeSeconds = 0.25;
	public float ShotLength { get; set; } = 3f;
	private StandardMaterial3D _material = null!;
	private Sprite3D _caption = null!;
	private Tween? _animation;

	public void Play(double speed = 1)
	{
		_animation?.Kill();
		_animation = CreateTween();
		_animation.SetSpeedScale((float)speed);
		_animation.TweenInterval(ImpactSeconds);
		_animation.TweenProperty(_material, "albedo_color", new Color("#f1763400"), FadeSeconds);
		_animation.Parallel().TweenProperty(_caption, "modulate", Colors.Transparent, FadeSeconds);
		_animation.TweenCallback(Callable.From(QueueFree));
	}

	public void Cancel()
	{
		_animation?.Kill();
		Visible = false;
		QueueFree();
	}

	public override void _ExitTree() => _animation?.Kill();

	public override void _Ready()
	{
		Vector2[][] strokes =
		[
			[new(10, 32), new(40, 28), new(80, 22), new(120, 18), new(160, 15), new(200, 13), new(240, 11), new(267, 9)],
			[new(10, 32), new(60, 33), new(120, 33), new(180, 33), new(220, 34), new(260, 35)],
			[new(100, 28), new(130, 25), new(160, 22), new(200, 20), new(230, 19), new(260, 18), new(256, 25), new(220, 26), new(180, 26), new(140, 27)],
		];
		_material = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color("#f17634"),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		for (var i = 0; i < strokes.Length; i++)
		{
			var depth = (i - 1) * 0.025f;
			var points = strokes[i].Select(point =>
				new Vector3((point.X - 267) / 257f * ShotLength, (32 - point.Y) * 0.01f, depth)).ToArray();
			var stroke = new MeshInstance3D
			{
				Name = $"Stroke{i}",
				Mesh = StrokeMesh.Create(points, 0.012f),
				MaterialOverride = _material,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			PresentationLayers.MarkWorld(stroke);
			AddChild(stroke);
		}

		var camera = GetViewport().GetCamera3D()
			?? throw new InvalidOperationException("Sting BZZ requires an active camera.");
		_caption = new Sprite3D
		{
			Name = "StingBzz",
			Texture = GD.Load<Texture2D>("res://assets/vfx/sting_bzz.png")
				?? throw new InvalidOperationException("Could not load Sting BZZ artwork."),
			TopLevel = true,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			Shaded = false,
			NoDepthTest = false,
			PixelSize = 1.8f / 353f,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
		};
		PresentationLayers.MarkWorld(_caption);
		AddChild(_caption);
		_caption.GlobalPosition = ToGlobal(Vector3.Left * ShotLength * 0.5f)
			+ camera.GlobalBasis.Y * 0.9f;
	}
}
