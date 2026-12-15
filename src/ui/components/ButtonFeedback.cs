using Godot;

namespace GrimSpace.Ui.Components;

internal sealed partial class ButtonFeedback : Node
{
	private BaseButton _button = null!;
	private Control[] _visuals = [];
	private (TextureRect Art, Color Tint)[] _art = [];
	private float _brightness = 1f;
	private float _scale = 1f;
	private float _targetScale = 1f;

	public override void _Ready()
	{
		_button = GetParent<BaseButton>();
		_visuals = _button.GetChildren().OfType<Control>().ToArray();
		_art = _visuals.OfType<TextureRect>()
			.Where(art => art.Material is ShaderMaterial)
			.Select(art => (art, art.SelfModulate))
			.ToArray();
		SetProcess(false);
		_button.Draw += RefreshFeedback;
	}

	public override void _Process(double delta)
	{
		_scale = Mathf.MoveToward(_scale, _targetScale, (float)delta * (_targetScale < 1f ? 0.72f : 0.24f));
		ApplyScale();
		if (_scale == _targetScale)
			SetProcess(false);
	}

	private void RefreshFeedback()
	{
		var mode = _button.GetDrawMode();
		var pressed = mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed;
		var highlighted = mode != BaseButton.DrawMode.Disabled
			&& (mode == BaseButton.DrawMode.Hover || _button.HasFocus());
		_targetScale = pressed ? 0.99f : highlighted ? 1.02f : 1f;
		SetProcess(_scale != _targetScale);
		if (_scale != 1f)
			ApplyScale();

		var brightness = pressed ? 0.80f : highlighted ? 1.30f : 1f;
		if (brightness == _brightness)
			return;

		_brightness = brightness;
		foreach (var (art, tint) in _art)
			art.SelfModulate = new Color(tint.R * brightness, tint.G * brightness, tint.B * brightness, tint.A);
	}

	private void ApplyScale()
	{
		// Move only the visuals; the button's layout and hit target stay fixed.
		var pivot = new Vector2(_button.Size.X * 0.5f, _button.Size.Y);
		foreach (var visual in _visuals)
		{
			visual.PivotOffset = pivot - visual.Position;
			visual.Scale = Vector2.One * _scale;
		}
	}
}
