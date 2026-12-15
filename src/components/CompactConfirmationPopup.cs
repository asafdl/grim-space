using Godot;

namespace GrimSpace.Components;

public sealed partial class CompactConfirmationPopup : PopupPanel
{
	private const int PopupWidth = 88;
	private const int PopupHeight = 36;
	private const string DefaultPrompt = "Confirm:";
	private readonly MarginContainer _margin;
	private readonly Label _prompt;
	private readonly Button _restoreButton;
	private Action? _confirmed;
	private Func<bool>? _restore;

	public CompactConfirmationPopup()
	{
		Exclusive = false;
		Unresizable = true;
		PopupHide += () =>
		{
			_confirmed = null;
			_restore = null;
		};

		_margin = new MarginContainer();
		_margin.AddThemeConstantOverride("margin_left", 6);
		_margin.AddThemeConstantOverride("margin_right", 6);
		_margin.AddThemeConstantOverride("margin_top", 4);
		_margin.AddThemeConstantOverride("margin_bottom", 4);
		AddChild(_margin);

		var content = new HBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		content.AddThemeConstantOverride("separation", 4);
		_margin.AddChild(content);

		_prompt = new Label
		{
			Text = DefaultPrompt,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		HudStyles.ApplyTextRole(_prompt, HudTextRole.Body);
		_prompt.AddThemeFontSizeOverride("font_size", 14);
		content.AddChild(_prompt);

		var confirm = new Button
		{
			Text = "✓",
			CustomMinimumSize = new Vector2(24, 24),
			FocusMode = Control.FocusModeEnum.All,
			ThemeTypeVariation = "MapIconButton",
		};
		confirm.AddThemeFontSizeOverride("font_size", 13);
		confirm.AddThemeColorOverride("font_color", HudStyles.AccentCyan);
		confirm.AddThemeColorOverride("font_hover_color", Colors.White);
		confirm.AddThemeColorOverride("font_pressed_color", Colors.White);
		confirm.Pressed += Confirm;
		content.AddChild(confirm);

		_restoreButton = new Button
		{
			Text = "↺",
			CustomMinimumSize = new Vector2(24, 24),
			FocusMode = Control.FocusModeEnum.All,
			ThemeTypeVariation = "MapIconButton",
			TooltipText = "Restore",
			Visible = false,
		};
		_restoreButton.AddThemeFontSizeOverride("font_size", 13);
		_restoreButton.AddThemeColorOverride("font_color", HudStyles.AccentCyan);
		_restoreButton.AddThemeColorOverride("font_hover_color", Colors.White);
		_restoreButton.AddThemeColorOverride("font_pressed_color", Colors.White);
		_restoreButton.Pressed += Restore;
		content.AddChild(_restoreButton);
	}

	public void Request(
		Control anchor,
		Action confirmed,
		string prompt = DefaultPrompt,
		Func<bool>? restore = null)
	{
		_confirmed = confirmed;
		_restore = restore;
		_prompt.Text = prompt;
		_restoreButton.Visible = restore is not null;
		var width = prompt == DefaultPrompt && restore is null
			? PopupWidth
			: Mathf.Max(PopupWidth, Mathf.CeilToInt(_margin.GetCombinedMinimumSize().X));
		var anchorRect = anchor.GetGlobalRect();
		var viewport = anchor.GetViewportRect();
		var x = Mathf.Clamp(
			anchorRect.End.X - width,
			viewport.Position.X,
			Mathf.Max(viewport.Position.X, viewport.End.X - width));
		var position = new Vector2I(
			Mathf.RoundToInt(x),
			Mathf.RoundToInt(anchorRect.End.Y + 4));
		Popup(new Rect2I(position, new Vector2I(width, PopupHeight)));
	}

	private void Confirm()
	{
		if (_confirmed is not { } confirmed)
			return;

		_confirmed = null;
		Hide();
		confirmed();
	}

	private void Restore()
	{
		if (_restore is not { } restore || !restore())
			return;

		_restore = null;
		Hide();
	}
}
