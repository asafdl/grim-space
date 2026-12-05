using Godot;
using GrimSpace.Application;
using GrimSpace.Components;
using GrimSpace.Ui.Components;

namespace GrimSpace.Education;

public sealed partial class HintDialogHost : CanvasLayer
{
	private const float DialogWidth = 560f;
	private const float Margin = 12f;

	private readonly UiNestedContainer _dialog;
	private readonly Label _message;
	private readonly CheckBox _showHints;
	private readonly Label _error;
	private Vector2 _requestedPosition;
	private Vector2 _anchor;

	public HintDialogHost()
	{
		Name = "HintDialogHost";
		Layer = 150;
		_dialog = new UiNestedContainer(UiContainerVisual.Simple)
		{
			CustomMinimumSize = new Vector2(DialogWidth, 0f),
			MouseFilter = Control.MouseFilterEnum.Stop,
			Visible = false,
		};
		_dialog.SetPalette(HudPalettes.Gold);
		_dialog.SetContentPadding(16, 10, 16, 10);
		_dialog.MinimumSizeChanged += ScheduleLayout;
		AddChild(_dialog);

		var content = new VBoxContainer();
		content.AddThemeConstantOverride("separation", 8);
		_dialog.SetContent(content);

		var header = new HBoxContainer();
		content.AddChild(header);
		_message = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
		};
		_message.AddThemeFontSizeOverride("font_size", 20);
		header.AddChild(_message);
		var close = new Button
		{
			Text = "×",
			TooltipText = "Close hint",
			ThemeTypeVariation = HudStyles.HeaderCloseButtonType,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			CustomMinimumSize = new Vector2(44f, 44f),
		};
		close.AddThemeFontSizeOverride("font_size", 30);
		close.Pressed += CloseHint;
		header.AddChild(close);

		_showHints = new CheckBox { Text = "Show hints" };
		_showHints.AddThemeFontSizeOverride("font_size", 18);
		_showHints.Toggled += OnShowHintsToggled;
		content.AddChild(_showHints);
		_error = new Label
		{
			Visible = false,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
		};
		_error.AddThemeFontSizeOverride("font_size", 18);
		content.AddChild(_error);
	}

	public override void _Ready() => HudThemes.Apply(_dialog, HudThemeFamily.Tutorial);

	public bool ShowHint(string message, Vector2 screenPosition, Vector2 anchor = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(message);
		if (!GameSettings.ReadShowHints())
		{
			CloseHint();
			return false;
		}

		_message.Text = message;
		_error.Visible = false;
		_showHints.SetPressedNoSignal(true);
		_requestedPosition = screenPosition;
		_anchor = anchor;
		_dialog.Visible = true;
		ScheduleLayout();
		return true;
	}

	public void MoveHint(Vector2 screenPosition)
	{
		if (!_dialog.Visible || _requestedPosition == screenPosition)
			return;

		_requestedPosition = screenPosition;
		PositionDialog();
	}

	public void UpdateHint(string message)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(message);
		if (!_dialog.Visible)
			return;

		_message.Text = message;
		ScheduleLayout();
	}

	public void CloseHint() => _dialog.Visible = false;

	public bool ContainsPoint(Vector2 screenPosition) =>
		_dialog.IsVisibleInTree() && _dialog.GetGlobalRect().HasPoint(screenPosition);

	private void OnShowHintsToggled(bool enabled)
	{
		var result = GameSettings.SaveShowHints(enabled);
		if (result != Error.Ok)
		{
			_showHints.SetPressedNoSignal(!enabled);
			_error.Text = "Could not save hint settings.";
			_error.Visible = true;
			GD.PushError($"Could not save hint settings: {result}");
			return;
		}

		if (!enabled)
			CloseHint();
	}

	private void ScheduleLayout() => Callable.From(ClampToViewport).CallDeferred();

	private void ClampToViewport()
	{
		if (!_dialog.Visible || !IsInsideTree())
			return;

		_dialog.ResetSize();
		PositionDialog();
	}

	private void PositionDialog()
	{
		var available = GetViewport().GetVisibleRect().Size - _dialog.Size;
		var position = _requestedPosition - _dialog.Size * _anchor;
		_dialog.Position = new Vector2(
			Mathf.Clamp(position.X, Margin, Mathf.Max(Margin, available.X - Margin)),
			Mathf.Clamp(position.Y, Margin, Mathf.Max(Margin, available.Y - Margin)));
	}
}
