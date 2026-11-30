using Godot;
using GrimSpace.Application;
using GrimSpace.Presentation;
using GrimSpace.Run.Items;
using GrimSpace.Units.Enums;

namespace GrimSpace.Battle.Presentation.Graphics;

public partial class CoreDropEffect : Node3D
{
	internal const double BattleStartDelaySeconds = 0.6;
	internal const double BubbleSeconds = 1.5;
	internal const double PopSeconds = 0.16;
	internal const double LabelDelaySeconds = 0.04;
	internal const double LabelSeconds = 0.65;
	private const float BubbleRadius = 0.4f;
	private const string LabelFontPath = "res://assets/ui/fonts/VT323-Regular.ttf";
	private static Font? _labelFont;

	private Node3D _bubble = null!;
	private Node3D _pop = null!;
	private MeshInstance3D _ring = null!;
	private readonly List<MeshInstance3D> _flecks = [];
	private Label3D _reward = null!;
	private Camera3D _camera = null!;
	private Color _tierColor;
	private double _elapsed;
	private double _startDelay;
	private double _pace;
	private bool _playSound;
	private bool _playing;
	private bool _popped;
	private bool _cancelled;
	private AudioStreamPlayer3D? _popSound;

	public void Play(
		CoreItem core,
		Camera3D camera,
		double startDelaySeconds = 0,
		double pace = 1,
		bool playSound = true)
	{
		ArgumentNullException.ThrowIfNull(core);
		ArgumentNullException.ThrowIfNull(camera);
		if (_playing)
			throw new InvalidOperationException("The core drop effect is already playing.");
		if (!double.IsFinite(startDelaySeconds) || startDelaySeconds < 0)
			throw new ArgumentOutOfRangeException(nameof(startDelaySeconds));
		if (!double.IsFinite(pace) || pace <= 0)
			throw new ArgumentOutOfRangeException(nameof(pace));

		var display = CoreItemPresentation.Create(core);
		var tierColor = CoreItemPresentation.TierColor(display.Tier);
		_tierColor = new Color(tierColor.Red, tierColor.Green, tierColor.Blue);
		_camera = camera;
		_startDelay = startDelaySeconds;
		_pace = pace;
		_playSound = playSound;
		_elapsed = 0;
		_popped = false;
		_cancelled = false;
		ProcessMode = ProcessModeEnum.Pausable;
		BuildEffect(display.Icon);
		_playing = true;
	}

	public void Cancel()
	{
		if (_cancelled)
			return;

		_cancelled = true;
		_playing = false;
		ProcessMode = ProcessModeEnum.Disabled;
		if (IsInstanceValid(_popSound))
			_popSound!.Stop();
		QueueFree();
	}

	public override void _Process(double delta)
	{
		if (!_playing || _cancelled)
			return;

		var previousAge = _elapsed - _startDelay;
		_elapsed += delta / _pace;
		if (_elapsed < _startDelay)
			return;

		var age = _elapsed - _startDelay;
		var popStart = age >= BubbleSeconds;
		var labelStart = BubbleSeconds + LabelDelaySeconds;
		var labelEnd = labelStart + LabelSeconds;
		if (age >= labelEnd)
		{
			_playing = false;
			Visible = false;
			if (IsInstanceValid(_popSound) && _popSound!.Playing)
				_popSound!.Finished += QueueFree;
			else
				QueueFree();
			return;
		}

		_bubble.Visible = age < BubbleSeconds;
		var popStarted = previousAge < BubbleSeconds && popStart;
		_pop.Visible = popStart && age < BubbleSeconds + PopSeconds || popStarted;
		_reward.Visible = age >= labelStart && age < labelEnd;
		if (_bubble.Visible)
		{
			var appear = Mathf.Clamp((float)(age / 0.22), 0f, 1f);
			var scale = Mathf.Lerp(0.15f, 1f, 1f - Mathf.Pow(1f - appear, 3f));
			_bubble.Scale = Vector3.One * scale;
			_bubble.Position = Vector3.Up * (0.45f + (float)age * 0.3f + Mathf.Sin((float)age * 5f) * 0.06f);
		}
		if (popStarted && !_popped)
		{
			_popped = true;
			if (_playSound)
			{
				_popSound = PresentationSfx.PlayWorldOneShot(
					this, Vector3.Zero, PresentationSfx.ItemDropPopPath);
				_popSound.VolumeDb = -10f;
			}
		}

		if (_pop.Visible)
		{
			var progress = (float)((age - BubbleSeconds) / PopSeconds);
			progress = Mathf.Clamp(progress, 0f, 0.95f);
			_pop.Position = Vector3.Up * PopHeight;
			_pop.Basis = _camera.GlobalBasis;
			_ring.Scale = Vector3.One * (1f + progress * 0.6f);
			_ring.Transparency = progress;
			for (var index = 0; index < _flecks.Count; index++)
			{
				var angle = Mathf.Tau * index / _flecks.Count;
				_flecks[index].Position = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f)
					* BubbleRadius * (1f + progress * 0.9f);
				_flecks[index].Scale = Vector3.One * (1f - progress * 0.9f);
				_flecks[index].Transparency = progress;
			}
		}
		if (_reward.Visible)
		{
			var progress = (float)((age - labelStart) / LabelSeconds);
			_reward.Position = Vector3.Up * (PopHeight + (1f - Mathf.Pow(1f - progress, 2f)) * 0.65f);
			_reward.Scale = Vector3.One * Mathf.Lerp(0.7f, 1f, Mathf.Clamp(progress / 0.15f, 0f, 1f));
			var alpha = 1f - Mathf.Clamp((progress - 0.15f) / 0.85f, 0f, 1f);
			_reward.Modulate = new Color(_tierColor, alpha);
			_reward.OutlineModulate = new Color(0.04f, 0.025f, 0.01f, alpha);
		}
	}

	private float PopHeight =>
		0.45f + (float)BubbleSeconds * 0.3f + Mathf.Sin((float)BubbleSeconds * 5f) * 0.06f;

	private void BuildEffect(string iconPath)
	{
		_bubble = new Node3D { Name = "DropBubble", Visible = false };
		AddChild(_bubble);
		var bubbleMaterial = new ShaderMaterial { Shader = ShieldFaceMaterials.Shader };
		bubbleMaterial.SetShaderParameter("team_color", ShieldFaceMaterials.TeamTint(ETeam.Player));
		bubbleMaterial.SetShaderParameter("bubble_radius", Vector3.One * BubbleRadius);
		_bubble.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = BubbleRadius, Height = BubbleRadius * 2f },
			MaterialOverride = bubbleMaterial,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		var icon = GD.Load<Texture2D>(iconPath)
			?? throw new InvalidOperationException($"Could not load item drop icon '{iconPath}'.");
		_bubble.AddChild(new Sprite3D
		{
			Texture = icon,
			PixelSize = BubbleRadius * 0.9f / System.Math.Max(icon.GetWidth(), icon.GetHeight()),
			Modulate = _tierColor,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			Shaded = false,
			NoDepthTest = false,
		});

		_pop = new Node3D { Name = "DropPop", Visible = false };
		AddChild(_pop);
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
		for (var index = 0; index < 8; index++)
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
			Font = _labelFont ??= GD.Load<Font>(LabelFontPath)
				?? throw new InvalidOperationException("Could not load the item drop label font."),
			FontSize = 64,
			OutlineSize = 12,
			PixelSize = 0.006f,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = false,
			Visible = false,
		};
		AddChild(_reward);
	}
}
