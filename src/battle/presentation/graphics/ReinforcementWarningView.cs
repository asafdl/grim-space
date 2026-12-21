using Godot;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Components;
using GrimSpace.Math.Grid;
using BoundedGrid = GrimSpace.Math.Grid.Grid;

namespace GrimSpace.Battle.Presentation.Graphics;

public sealed partial class ReinforcementWarningView : Node3D
{
	private Node3D _vector = null!;
	private CanvasLayer _layer = null!;

	internal void Build(BattleControlHints hints, TurnFlowBar flow)
	{
		AddAttackVector();
		AddInboundWarning(hints, flow);
	}

	internal void Apply(BoundedGrid grid, Coord? approach)
	{
		_vector.Visible = _layer.Visible = approach.HasValue;
		if (approach is not { } direction)
			return;

		var outward = new Vector3(direction.X, direction.Y, direction.Z);
		var up = direction.Y == 0 ? Vector3.Up : Vector3.Forward;
		_vector.Basis = new Basis(outward, up, outward.Cross(up));
		var center = WorldMapping.GridCenter(grid);
		_vector.Position = center + outward * Mathf.Abs(outward.Dot(center));
	}

	private void AddAttackVector()
	{
		var color = HudPalettes.Gold.Secondary;
		_vector = new Node3D { Name = "AttackVector", Visible = false };
		AddChild(_vector);
		Vector3[] outline =
		[
			new(0f, 0f, 0f), new(2.1f, 2.1f, 0f), new(3.5f, 2.1f, 0f),
			new(1.4f, 0f, 0f), new(3.5f, -2.1f, 0f), new(2.1f, -2.1f, 0f),
		];
		var mesh = new ImmediateMesh();
		mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
		foreach (var index in new[] { 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 5 })
			mesh.SurfaceAddVertex(outline[index]);
		mesh.SurfaceEnd();

		for (var i = 0; i < 3; i++)
		{
			var material = new StandardMaterial3D
			{
				AlbedoColor = new Color(color * 0.48f, 0.40f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			var chevron = new MeshInstance3D
			{
				Position = new Vector3(8f - i * 2.4f, 0f, 0f),
				Mesh = mesh,
				MaterialOverride = material,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_vector.AddChild(chevron);
			var delay = i * 0.40;
			var pulse = chevron.CreateTween().SetLoops();
			pulse.TweenMethod(Callable.From<float>(phase =>
			{
				var strength = Mathf.Sin(phase * Mathf.Pi);
				strength *= strength;
				material.AlbedoColor = new Color(color * (0.48f + 1.25f * strength), 0.40f + 0.35f * strength);
			}), 0f, 1f, 1.25).SetDelay(delay);
			pulse.TweenInterval(3.3 - delay);
		}
	}

	private void AddInboundWarning(BattleControlHints hints, TurnFlowBar flow)
	{
		var palette = HudPalettes.Gold;
		var material = new ShaderMaterial
		{
			Shader = GD.Load<Shader>("res://assets/ui/components/runtime/button_palette.gdshader")
				?? throw new InvalidOperationException("Could not load the HUD palette shader."),
		};
		material.SetShaderParameter("surface_color", palette.DeepSurface);
		material.SetShaderParameter("edge_color", palette.Secondary);
		material.SetShaderParameter("palette_mix", 1f);
		var badge = new Control
		{
			Size = new Vector2(132, 64),
			Theme = HudThemes.Load(HudThemeFamily.Battle),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		var hex = new TextureRect
		{
			Texture = GD.Load<Texture2D>("res://assets/ui/components/runtime/inbound_hex_neutral.png")
				?? throw new InvalidOperationException("Could not load the inbound warning hexagon."),
			Material = material,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		badge.AddChild(hex);
		hex.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		var rippleSize = new Vector2(114, 52);
		var ripple = new TextureRect
		{
			Position = (badge.Size - rippleSize) * 0.5f,
			Size = rippleSize,
			PivotOffset = rippleSize * 0.5f,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Texture = new GradientTexture2D
			{
				Fill = GradientTexture2D.FillEnum.Radial,
				FillFrom = new Vector2(0.5f, 0.5f),
				FillTo = new Vector2(1f, 0.5f),
				Gradient = new Gradient
				{
					Offsets = [0f, 0.8f, 0.91f, 1f],
					Colors = [new Color(0.8f, 0.8f, 0.8f, 0f), new Color(0.8f, 0.8f, 0.8f, 0f),
						new Color(0.95f, 0.95f, 0.95f, 0.35f), new Color(0.8f, 0.8f, 0.8f, 0f)],
				},
			},
		};
		badge.AddChild(ripple);
		var label = new Label
		{
			Text = "ENEMIES\nINBOUND",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		label.AddThemeFontSizeOverride("font_size", 12);
		label.AddThemeColorOverride("font_color", palette.Title.Lightened(0.62f));
		label.AddThemeColorOverride("font_outline_color", palette.DeepSurface);
		label.AddThemeConstantOverride("outline_size", 4);
		badge.AddChild(label);
		label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_layer = new CanvasLayer { Name = "InboundWarning", Layer = 10, Visible = false };
		AddChild(_layer);
		_layer.AddChild(badge);
		void AlignBadge()
		{
			var controls = hints.GetGlobalRect();
			var turnFlow = flow.GetGlobalRect();
			var left = Mathf.Max(controls.End.X + 8f, (controls.End.X + turnFlow.Position.X - badge.Size.X) * 0.5f);
			badge.Position = new Vector2(left, (controls.Position.Y + controls.End.Y - badge.Size.Y) * 0.5f);
		}
		hints.ItemRectChanged += AlignBadge;
		flow.ItemRectChanged += AlignBadge;
		Callable.From(AlignBadge).CallDeferred();

		var pulse = ripple.CreateTween().SetLoops();
		pulse.TweenCallback(Callable.From(() =>
		{
			ripple.Scale = Vector2.One * 0.16f;
			ripple.Modulate = Colors.White;
		}));
		pulse.TweenProperty(ripple, "scale", Vector2.One, 2.0);
		pulse.Parallel().TweenProperty(ripple, "modulate:a", 0f, 1.2).SetDelay(0.8);
		pulse.TweenInterval(2.5);
	}

}
