using Godot;
using GrimSpace.Presentation.Menu;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class NewGameSetupPreview : Control
{
	private NewGameSetupMenu _menu = null!;
	private Label _status = null!;

	public override void _Ready()
	{
		AddChild(new ColorRect
		{
			AnchorsPreset = (int)LayoutPreset.FullRect,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			Color = new Color(0.005f, 0.012f, 0.025f),
			MouseFilter = MouseFilterEnum.Ignore,
		});
		_status = new Label
		{
			Text = "Dev preview - press R to reopen",
			OffsetLeft = 20,
			OffsetTop = 20,
			OffsetRight = 500,
			OffsetBottom = 60,
			MouseFilter = MouseFilterEnum.Ignore,
			ZIndex = 1,
		};
		_status.AddThemeFontSizeOverride("font_size", 18);
		AddChild(_status);
		_menu = new NewGameSetupMenu();
		_menu.StartRequested += _ => _status.Text = "Preview only - no run started";
		AddChild(_menu);
		_menu.Open(tutorialsEnabled: true);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_menu.IsOpen || @event is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.R })
			return;

		_status.Text = "Dev preview - press R to reopen";
		_menu.Open(tutorialsEnabled: true);
		GetViewport().SetInputAsHandled();
	}
}
