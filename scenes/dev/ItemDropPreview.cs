using Godot;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Units.Enums;

namespace GrimSpace.Dev;

public partial class ItemDropPreview : Node3D
{
	private const double IntactSeconds = 1.2;
	private const double DropDelaySeconds = 0.6;
	private const double BubbleSeconds = 1.5;
	private const double PopSeconds = 0.16;
	private const double LabelDelaySeconds = 0.04;
	private const double LabelSeconds = 0.65;
	private const double RestSeconds = 1.0;
	private const float BubbleRadius = 0.4f;
	private static readonly string[] IconPaths =
	[
		"res://assets/ui/items/cores/generator.png",
		"res://assets/ui/items/cores/lightning_cannon.png",
		"res://assets/ui/items/cores/shield.png",
	];

	private Camera3D _camera = null!;
	private Label _status = null!;
	private Font _font = null!;
	private Texture2D[] _icons = [];
	private Node3D _stage = null!;
	private Node3D _ship = null!;
	private Node3D _bubble = null!;
	private Node3D _pop = null!;
	private MeshInstance3D _ring = null!;
	private readonly List<MeshInstance3D> _flecks = [];
	private Label3D _reward = null!;
	private double _elapsed;
	private int _iconIndex;
	private bool _destroyed;
	private bool _popped;
	private bool _paused;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		_camera = GetNode<Camera3D>("Camera3D");
		_camera.LookAt(Vector3.Zero, Vector3.Up);
		_status = GetNode<Label>("CanvasLayer/StatusLabel");
		_font = GD.Load<Font>("res://assets/ui/fonts/VT323-Regular.ttf")
			?? throw new InvalidOperationException("Could not load the item drop label font.");
		_icons = IconPaths.Select(path => GD.Load<Texture2D>(path)
			?? throw new InvalidOperationException($"Could not load item drop icon '{path}'.")).ToArray();
		Restart();
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;
		switch (key.Keycode)
		{
			case Key.Space:
				Restart();
				break;
			case Key.Left:
			case Key.Right:
				_iconIndex = (_iconIndex + (key.Keycode == Key.Right ? 1 : _icons.Length - 1)) % _icons.Length;
				Restart();
				break;
			case Key.P:
				_paused = !_paused;
				GetTree().Paused = _paused;
				break;
			default:
				return;
		}
		UpdateStatus();
		GetViewport().SetInputAsHandled();
	}

	public override void _ExitTree()
	{
		if (_paused)
			GetTree().Paused = false;
	}

	public override void _Process(double delta)
	{
		if (_paused)
			return;
		_elapsed += delta;
		var dropStart = IntactSeconds + DropDelaySeconds;
		var popStart = dropStart + BubbleSeconds;
		var labelStart = popStart + LabelDelaySeconds;
		var labelEnd = labelStart + LabelSeconds;
		var popHeight = 0.45f + (float)BubbleSeconds * 0.3f + Mathf.Sin((float)BubbleSeconds * 5f) * 0.06f;
		if (_elapsed >= labelEnd + RestSeconds)
		{
			Restart();
			return;
		}
		if (!_destroyed && _elapsed >= IntactSeconds)
		{
			_destroyed = true;
			_ship.Visible = false;
			OneShotParticles.PlayShipDestruction(_stage, Vector3.Zero, 1.1f);
		}
		if (!_destroyed)
			_ship.RotateY((float)delta * 0.2f);
		if (!_popped && _elapsed >= popStart)
		{
			_popped = true;
			var sound = PresentationSfx.PlayWorldOneShot(
				_stage, Vector3.Up * popHeight, "res://assets/sfx/ui/item_drop_pop.wav");
			sound.VolumeDb = -10f;
		}

		_bubble.Visible = _elapsed >= dropStart && _elapsed < popStart;
		_pop.Visible = _elapsed >= popStart && _elapsed < popStart + PopSeconds;
		_reward.Visible = _elapsed >= labelStart && _elapsed < labelEnd;
		if (_bubble.Visible)
		{
			var age = (float)(_elapsed - dropStart);
			var appear = Mathf.Clamp(age / 0.22f, 0f, 1f);
			var scale = Mathf.Lerp(0.15f, 1f, 1f - Mathf.Pow(1f - appear, 3f));
			_bubble.Scale = Vector3.One * scale;
			_bubble.Position = Vector3.Up * (0.45f + age * 0.3f + Mathf.Sin(age * 5f) * 0.06f);
		}
		if (_pop.Visible)
		{
			var progress = (float)((_elapsed - popStart) / PopSeconds);
			_pop.Position = Vector3.Up * popHeight;
			_pop.Basis = _camera.GlobalBasis;
			_ring.Scale = Vector3.One * (1f + progress * 0.6f);
			_ring.Transparency = progress;
			for (var i = 0; i < _flecks.Count; i++)
			{
				var angle = Mathf.Tau * i / _flecks.Count;
				_flecks[i].Position = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f)
					* BubbleRadius * (1f + progress * 0.9f);
				_flecks[i].Scale = Vector3.One * (1f - progress * 0.9f);
				_flecks[i].Transparency = progress;
			}
		}
		if (_reward.Visible)
		{
			var progress = (float)((_elapsed - labelStart) / LabelSeconds);
			_reward.Position = Vector3.Up * (popHeight + (1f - Mathf.Pow(1f - progress, 2f)) * 0.65f);
			_reward.Scale = Vector3.One * Mathf.Lerp(0.7f, 1f, Mathf.Clamp(progress / 0.15f, 0f, 1f));
			var alpha = 1f - Mathf.Clamp((progress - 0.15f) / 0.85f, 0f, 1f);
			_reward.Modulate = new Color(1f, 0.91f, 0.55f, alpha);
			_reward.OutlineModulate = new Color(0.04f, 0.025f, 0.01f, alpha);
		}
		UpdateStatus();
	}

	private void Restart()
	{
		if (_stage is not null)
		{
			_stage.Visible = false;
			_stage.QueueFree();
		}
		_elapsed = 0;
		_destroyed = false;
		_popped = false;
		_flecks.Clear();
		_stage = new Node3D { Name = "PreviewCycle", ProcessMode = ProcessModeEnum.Pausable };
		AddChild(_stage);
		_ship = new Node3D();
		_ship.AddChild(ShipMesh.CreateHull(EType.Fighter));
		_stage.AddChild(_ship);

		_bubble = new Node3D { Visible = false };
		_stage.AddChild(_bubble);
		var bubbleMaterial = new ShaderMaterial { Shader = ShieldFaceMaterials.Shader };
		bubbleMaterial.SetShaderParameter("team_color", new Color(0.52f, 0.68f, 0.76f));
		bubbleMaterial.SetShaderParameter("bubble_radius", Vector3.One * BubbleRadius);
		_bubble.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = BubbleRadius, Height = BubbleRadius * 2f },
			MaterialOverride = bubbleMaterial,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		var icon = _icons[_iconIndex];
		_bubble.AddChild(new Sprite3D
		{
			Texture = icon,
			PixelSize = BubbleRadius * 0.9f / System.Math.Max(icon.GetWidth(), icon.GetHeight()),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			Shaded = false,
			NoDepthTest = false,
		});

		_pop = new Node3D { Visible = false };
		_stage.AddChild(_pop);
		var popMaterial = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.75f, 0.92f, 1f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};
		_ring = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = BubbleRadius * 0.975f, OuterRadius = BubbleRadius * 1.025f },
			MaterialOverride = popMaterial,
			RotationDegrees = new Vector3(90f, 0f, 0f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		_pop.AddChild(_ring);
		var fleckMesh = new SphereMesh { Radius = BubbleRadius * 0.075f, Height = BubbleRadius * 0.15f };
		for (var i = 0; i < 8; i++)
		{
			var fleck = new MeshInstance3D
			{
				Mesh = fleckMesh,
				MaterialOverride = popMaterial,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_pop.AddChild(fleck);
			_flecks.Add(fleck);
		}
		_reward = new Label3D
		{
			Text = "ITEM +1",
			Font = _font,
			FontSize = 64,
			OutlineSize = 12,
			PixelSize = 0.006f,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = false,
			Visible = false,
		};
		_stage.AddChild(_reward);
		UpdateStatus();
	}

	private void UpdateStatus()
	{
		var dropStart = IntactSeconds + DropDelaySeconds;
		var phase = _elapsed < IntactSeconds ? "Enemy alive"
			: _elapsed < dropStart ? "Death animation"
			: _elapsed < dropStart + BubbleSeconds ? "Item bubble"
			: _elapsed < dropStart + BubbleSeconds + PopSeconds ? "Pop + ITEM +1"
			: _elapsed < dropStart + BubbleSeconds + LabelDelaySeconds + LabelSeconds ? "ITEM +1"
			: "Replay shortly";
		_status.Text = $"Item drop VFX prototype - no inventory changes\n"
			+ $"Space: replay  |  Left / Right: item icon  |  P: pause\n"
			+ $"{phase}{(_paused ? " (paused)" : "")}  |  Icon {_iconIndex + 1}/{_icons.Length}";
	}
}
