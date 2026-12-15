using Godot;
using GrimSpace.Components;

namespace GrimSpace.Ui.Components;

public enum UiButtonVisual
{
	Action,
	Compact,
	Back,
	Technical,
	Framed,
	WideBeveled,
}

public sealed partial class UiButton : BaseButton, IUiSized
{
	private readonly UiSizing _sizing;
	public UiSize DefaultSize => _sizing.DefaultSize;
	public UiSizeOverride? SizeOverride
	{
		get => _sizing.SizeOverride;
		set => _sizing.SizeOverride = value;
	}

	private const string ActionTexturePath =
		"res://assets/ui/components/runtime/button_base.png";
	private const string BackTexturePath =
		"res://assets/ui/components/runtime/back_tag_base.png";
	private const string CompactTexturePath =
		"res://assets/ui/components/runtime/compact_button_base.png";
	private const string TechnicalTexturePath =
		"res://assets/ui/components/runtime/button_technical_base.png";
	private const string FramedTexturePath =
		"res://assets/ui/components/runtime/button_framed_base.png";
	private const string WideBeveledTexturePath =
		"res://assets/ui/components/runtime/button_wide_beveled_base.png";
	private const string ShaderPath =
		"res://assets/ui/components/runtime/button_palette.gdshader";

	private readonly TextureRect _background;
	private readonly Label _label;
	private readonly MarginContainer _contentMargin;
	private readonly HBoxContainer _content;
	private Control? _trailingContent;
	private readonly ShaderMaterial _paletteMaterial;
	private HudPalette _palette;
	private HudActionKind _kind;
	private UiButtonVisual _visual = UiButtonVisual.Action;
	private bool _integrated;

	public UiButton() : this("", HudActionKind.Secondary, HudPalettes.BlueCyan)
	{
	}

	public UiButton(
		string text,
		HudActionKind kind = HudActionKind.Secondary,
		HudPalette? palette = null)
	{
		var texture = LoadTexture(ActionTexturePath);
		var shader = GD.Load<Shader>(ShaderPath)
			?? throw new InvalidOperationException($"Could not load sci-fi palette shader '{ShaderPath}'.");

		_palette = palette ?? HudPalettes.BlueCyan;
		_kind = kind;
		_sizing = new UiSizing(this, new UiSize(145f, 44f));
		SizeFlagsHorizontal = SizeFlags.ExpandFill;
		FocusMode = FocusModeEnum.All;
		MouseDefaultCursorShape = CursorShape.PointingHand;

		_paletteMaterial = new ShaderMaterial { Shader = shader };
		_background = new TextureRect
		{
			Texture = texture,
			Material = _paletteMaterial,
			AnchorsPreset = (int)LayoutPreset.FullRect,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			MouseFilter = MouseFilterEnum.Ignore,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
		};
		AddChild(_background);

		_contentMargin = new MarginContainer
		{
			AnchorsPreset = (int)LayoutPreset.FullRect,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		_contentMargin.AddThemeConstantOverride("margin_left", 16);
		_contentMargin.AddThemeConstantOverride("margin_right", 16);
		AddChild(_contentMargin);
		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		_contentMargin.AddChild(center);
		_content = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		_content.AddThemeConstantOverride("separation", 8);
		center.AddChild(_content);

		_label = new Label
		{
			Text = text,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		_content.AddChild(_label);

		MouseEntered += RefreshVisualState;
		MouseExited += RefreshVisualState;
		FocusEntered += RefreshVisualState;
		FocusExited += RefreshVisualState;
		ButtonDown += RefreshVisualState;
		ButtonUp += RefreshVisualState;
		AddChild(new ButtonFeedback());
		RefreshVisualState();
		UpdateMinimumSize();
	}

	public string Text
	{
		get => _label.Text;
		set
		{
			_label.Text = value;
			UpdateMinimumSize();
		}
	}

	public override Vector2 _GetMinimumSize()
	{
		return _contentMargin.GetCombinedMinimumSize();
	}

	public void SetTrailingContent(Control content)
	{
		ArgumentNullException.ThrowIfNull(content);
		_trailingContent?.QueueFree();
		_trailingContent = content;
		_content.AddChild(content);
		UpdateMinimumSize();
		RefreshVisualState();
	}

	public void SetPalette(HudPalette palette)
	{
		_palette = palette;
		RefreshVisualState();
	}

	public void SetActionKind(HudActionKind kind)
	{
		_kind = kind;
		RefreshVisualState();
	}

	public void SetFontSize(int fontSize)
	{
		_label.AddThemeFontSizeOverride("font_size", fontSize);
		UpdateMinimumSize();
	}

	public void SetVisual(UiButtonVisual visual)
	{
		_visual = visual;
		_background.Texture = LoadTexture(visual switch
		{
			UiButtonVisual.Back => BackTexturePath,
			UiButtonVisual.Compact => CompactTexturePath,
			UiButtonVisual.Technical => TechnicalTexturePath,
			UiButtonVisual.Framed => FramedTexturePath,
			UiButtonVisual.WideBeveled => WideBeveledTexturePath,
			_ => ActionTexturePath,
		});
		_sizing.SetDefaultSize(visual switch
		{
			UiButtonVisual.Back => new UiSize(147f, 46f),
			UiButtonVisual.Compact => new UiSize(133f, 46f),
			UiButtonVisual.Technical => new UiSize(157f, 46f),
			UiButtonVisual.Framed => new UiSize(151f, 52f),
			UiButtonVisual.WideBeveled => new UiSize(159f, 54f),
			_ => new UiSize(145f, 44f),
		});
		_contentMargin.AddThemeConstantOverride("margin_left", visual == UiButtonVisual.Back ? 12 : 16);
		_contentMargin.AddThemeConstantOverride("margin_right", visual == UiButtonVisual.Back ? 20 : 16);
		UpdateMinimumSize();
		RefreshVisualState();
	}

	public void SetIntegrated(bool integrated)
	{
		_integrated = integrated;
		_background.Visible = !integrated;
		RefreshVisualState();
	}

	private void RefreshVisualState()
	{
		var edge = _kind == HudActionKind.Destructive
			? new Color(0.92f, 0.32f, 0.34f)
			: _kind == HudActionKind.Primary
				? _palette.Highlight
				: _palette.Secondary;
		var surface = _palette.DeepSurface;
		var brightness = 1f;

		if (Disabled)
		{
			brightness = 0.5f;
		}
		else if (ButtonPressed)
		{
			surface = surface.Lerp(edge, 0.24f);
			brightness = 1.16f;
		}
		else if (IsHovered() || HasFocus())
		{
			surface = surface.Lerp(edge, 0.16f);
			brightness = 1.1f;
		}
		else if (_integrated)
		{
			brightness = 0.82f;
		}

		_paletteMaterial.SetShaderParameter("surface_color", surface);
		_paletteMaterial.SetShaderParameter("edge_color", edge);
		_paletteMaterial.SetShaderParameter(
			"palette_mix",
			_visual == UiButtonVisual.Back
				|| _visual == UiButtonVisual.Framed
				|| _kind == HudActionKind.Destructive
				|| _palette != HudPalettes.BlueCyan
				? 1f
				: 0f);
		_paletteMaterial.SetShaderParameter("brightness", brightness);
		_label.Modulate = Disabled
			? HudPalettes.WithAlpha(Colors.White, 0.38f)
			: _integrated && !IsHovered() && !HasFocus()
				? edge.Lerp(Colors.White, 0.35f)
				: Colors.White;
		if (_trailingContent is not null)
			_trailingContent.Modulate = _label.Modulate;
	}

	private static Texture2D LoadTexture(string path) =>
		GD.Load<Texture2D>(path)
		?? throw new InvalidOperationException($"Could not load sci-fi button texture '{path}'.");
}
