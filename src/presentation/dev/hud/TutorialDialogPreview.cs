using Godot;
using GrimSpace.Application;
using GrimSpace.Education;
using GrimSpace.Tutorials;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class TutorialDialogPreview : Control
{
	private readonly record struct Page(
		string Title,
		string Message,
		string? Accept = null,
		string? Assistance = null,
		string? AssistanceAction = null);

	private readonly TutorialDialogHost _host = new();
	private Label _chrome = null!;
	private int _index;

	public override void _Ready()
	{
		_chrome = UiHudPreviewChrome.Attach(this, "Tutorial dialog preview", "");
		AddChild(_host);
		_host.Dialog.Accepted += Next;
		_host.Dialog.AssistanceRequested += Next;
		ShowPage();
	}

	public override void _Input(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;

		var step = key.Keycode switch
		{
			Key.Right or Key.D => 1,
			Key.Left or Key.A => -1,
			_ => 0,
		};
		if (step == 0)
			return;

		_index = (_index + step + Pages.Length) % Pages.Length;
		ShowPage();
		GetViewport().SetInputAsHandled();
	}

	private void Next()
	{
		_index = (_index + 1) % Pages.Length;
		ShowPage();
	}

	private void ShowPage()
	{
		var page = Pages[_index];
		_chrome.Text = $"Tutorial dialog preview\nLeft / Right to switch  ·  {_index + 1}/{Pages.Length}  {page.Title}";
		_host.Dialog.Open(new TutorialDialogContent(page.Title, page.Message, page.Accept));
		if (page.Assistance is not null)
			_host.Dialog.ShowAssistance(new TutorialAssistanceContent(page.Assistance, page.AssistanceAction!));
	}

	private static Page[] Pages =>
	[
		new(
			"Binding glyphs",
			GlyphMessage(),
			"Next",
			$"Assistance keeps the same chips. Hold {GameInputBindings.RichLabel("battle_isolate_movement")} or click {GameInputBindings.RichLabel(KeyBinding.Mouse(MouseButton.Left))}.",
			"Next"),
		new("Line up a shot", TutorialCopy.ShieldApproach),
		new("Camera", TutorialCopy.CameraControls),
		new("Preview your attack", TutorialCopy.QueueShieldShot),
		new(
			"Shields absorb the shot",
			TutorialCopy.UndoShieldShot,
			Assistance: TutorialCopy.UndoAndRetryAssistance,
			AssistanceAction: TutorialCopy.TryAgainAction),
		new("Find a killing angle", TutorialCopy.FindKillShot),
		new("Execute your plan", TutorialCopy.ExecuteKillShot),
		new("Good Luck Pilot", TutorialCopy.EndBattleDialog, "Accept"),
	];

	private static string GlyphMessage()
	{
		string Mouse(MouseButton button) => GameInputBindings.RichLabel(KeyBinding.Mouse(button));
		return
			"Mouse buttons:\n" +
			$"- Select {Mouse(MouseButton.Left)}\n" +
			$"- Orbit {Mouse(MouseButton.Right)}\n" +
			$"- Pan {Mouse(MouseButton.Middle)}\n" +
			$"- Zoom {Mouse(MouseButton.WheelUp)}\n" +
			"Keys:\n" +
			$"- Undo {GameInputBindings.RichLabel("battle_undo")}\n" +
			$"- Hold {GameInputBindings.RichLabel("battle_isolate_movement")}\n" +
			$"- Execute {GameInputBindings.RichLabel("battle_end_turn")}   Ability {GameInputBindings.RichLabel("battle_ability_1")}\n" +
			$"- Either binding {GameInputBindings.RichLabel("battle_zoom_in")}\n" +
			$"- Button without an icon {Mouse(MouseButton.Xbutton1)}";
	}
}
