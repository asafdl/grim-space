using Godot;
using GrimSpace.Components;

namespace GrimSpace.Ui.Components;

public sealed partial class UiInventorySlot : BaseButton, IUiSized
{
	private const string FramePath = "res://assets/ui/components/runtime/status_square_frame_neutral.png";
	private const string ShaderPath = "res://assets/ui/components/runtime/palette_remap.gdshader";

	private readonly UiSizing _sizing;
	private readonly ShaderMaterial _material;
	private readonly TextureRect _icon;
	private HudPalette _palette;
	private Color _iconColor = Colors.White;
	private bool _selected;

	public UiSize DefaultSize => _sizing.DefaultSize;
	public UiSizeOverride? SizeOverride
	{
		get => _sizing.SizeOverride;
		set => _sizing.SizeOverride = value;
	}

	public UiInventorySlot() : this(HudPalettes.BlueCyan)
	{
	}

	public UiInventorySlot(HudPalette palette)
	{
		_palette = palette;
		_sizing = new UiSizing(this, new UiSize(96f, 96f));
		FocusMode = FocusModeEnum.All;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		_material = new ShaderMaterial
		{
			Shader = GD.Load<Shader>(ShaderPath)
				?? throw new InvalidOperationException($"Could not load UI palette shader '{ShaderPath}'."),
		};
		var frame = new TextureRect
		{
			Texture = GD.Load<Texture2D>(FramePath)
				?? throw new InvalidOperationException($"Could not load inventory slot frame '{FramePath}'."),
			Material = _material,
			// The extracted artwork has transparent margins; keep the visible frame near the slot bounds.
			AnchorLeft = -0.09f,
			AnchorTop = -0.09f,
			AnchorRight = 1.09f,
			AnchorBottom = 1.09f,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(frame);
		_icon = new TextureRect
		{
			AnchorLeft = 0.18f,
			AnchorTop = 0.18f,
			AnchorRight = 0.82f,
			AnchorBottom = 0.82f,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_icon);

		MouseEntered += RefreshVisualState;
		MouseExited += RefreshVisualState;
		FocusEntered += RefreshVisualState;
		FocusExited += RefreshVisualState;
		ButtonDown += RefreshVisualState;
		ButtonUp += RefreshVisualState;
		RefreshVisualState();
	}

	public void SetIcon(Texture2D? icon, Color? color = null)
	{
		_icon.Texture = icon;
		_iconColor = color ?? Colors.White;
		RefreshVisualState();
	}

	public void SetPalette(HudPalette palette)
	{
		_palette = palette;
		RefreshVisualState();
	}

	public void SetSelected(bool selected)
	{
		_selected = selected;
		RefreshVisualState();
	}

	public void SetEnabled(bool enabled)
	{
		Disabled = !enabled;
		RefreshVisualState();
	}

	private void RefreshVisualState()
	{
		var active = !Disabled && (_selected || IsHovered() || HasFocus() || ButtonPressed);
		var edge = active ? _palette.Highlight : _palette.Secondary;
		var surface = active ? _palette.DeepSurface.Lerp(edge, 0.16f) : _palette.DeepSurface;
		_material.SetShaderParameter("surface_color", surface);
		_material.SetShaderParameter("edge_color", edge);
		_material.SetShaderParameter("glow_color", edge);
		_material.SetShaderParameter("glow_strength", active ? 0.4f : 0f);
		_icon.Modulate = Disabled ? HudPalettes.WithAlpha(_iconColor, _iconColor.A * 0.38f) : _iconColor;
		Modulate = Disabled ? HudPalettes.WithAlpha(Colors.White, 0.5f) : Colors.White;
	}
}
