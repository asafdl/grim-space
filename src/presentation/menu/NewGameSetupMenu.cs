using Godot;
using GrimSpace.Components;
using GrimSpace.Ui.Components;

namespace GrimSpace.Presentation.Menu;

public sealed partial class NewGameSetupMenu : Control
{
	public readonly record struct Selection(
		double DifficultyMultiplier,
		bool TutorialsEnabled,
		string FleetName,
		string FlagId);

	private static readonly string[] FleetAdjectives =
		["Iron", "Void", "Ashen", "Crimson", "Silent", "Rustbound", "Lost", "Stellar"];
	private static readonly string[] FleetNouns =
		["Vultures", "Wanderers", "Corsairs", "Hounds", "Drifters", "Comets", "Ravens", "Marauders"];
	private static readonly (string Name, double Multiplier)[] Difficulties =
		[("Beginner", 0.5), ("Veteran", 1.0), ("Expert", 1.5)];

	private ModalShell _shell = null!;
	private Label _error = null!;
	private Label _difficultyLabel = null!;
	private UiToggle _tutorial = null!;
	private TextureRect _flag = null!;
	private Label _nameDisplay = null!;
	private InlineEditor _nameEditor = null!;
	private Control? _previousFocus;
	private string _fleetName = "";
	private int _difficultyIndex = 1;
	private int _flagIndex;

	public event Action<Selection>? StartRequested;
	public event Action? Closed;

	public override void _Ready()
	{
		AnchorsPreset = (int)LayoutPreset.FullRect;
		AnchorRight = 1f;
		AnchorBottom = 1f;
		GrowHorizontal = GrowDirection.Both;
		GrowVertical = GrowDirection.Both;
		MouseFilter = MouseFilterEnum.Ignore;

		_shell = new ModalShell(UiContainerVisual.Modal, HudThemeFamily.Tutorial, HudPalettes.PurpleRed);
		AddChild(_shell);
		_shell.SetHeader(HudHeaderMode.TitleOnly);
		_shell.SetDismissVisible(true);
		_shell.Closed += () =>
		{
			_nameEditor.Cancel();
			var previousFocus = _previousFocus;
			_previousFocus = null;
			if (GodotObject.IsInstanceValid(previousFocus) && previousFocus.IsVisibleInTree())
				previousFocus.GrabFocus();
			Closed?.Invoke();
		};
		_shell.SetBody(BuildContent());
		_shell.SetFooterButtonVisual(UiButtonVisual.WideBeveled);
		_error = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
		};
		_error.AddThemeColorOverride("font_color", Colors.OrangeRed);
		_shell.SetFooterCenterContent(_error);
		_shell.SetFooter(
		[
			new HudAction("Cancel", HudActionKind.Secondary, _shell.Close),
			new HudAction("Start Run", HudActionKind.Primary, RequestStart),
		]);

		GetViewport().SizeChanged += FitPanel;
		FitPanel();
	}

	public override void _ExitTree()
	{
		GetViewport().SizeChanged -= FitPanel;
	}

	private Control BuildContent()
	{
		var content = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		content.AddThemeConstantOverride("separation", 24);
		var options = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		var identity = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		options.AddThemeConstantOverride("separation", 24);
		identity.AddThemeConstantOverride("separation", 24);
		content.AddChild(options);
		content.AddChild(identity);

		_difficultyLabel = new Label
		{
			Text = Difficulties[_difficultyIndex].Name,
			CustomMinimumSize = new Vector2(150f, 44f),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};
		_difficultyLabel.AddThemeFontSizeOverride("font_size", 22);
		var difficulty = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
		difficulty.AddThemeConstantOverride("separation", 8);
		difficulty.AddChild(HudCycleArrow.Create(-1, 44, "Previous difficulty", () => CycleDifficulty(-1)));
		difficulty.AddChild(_difficultyLabel);
		difficulty.AddChild(HudCycleArrow.Create(1, 44, "Next difficulty", () => CycleDifficulty(1)));
		options.AddChild(SettingGroup("Difficulty", difficulty));

		_tutorial = new UiToggle(true, HudPalettes.PurpleRed);
		options.AddChild(SettingGroup("Play Tutorial", _tutorial));
		identity.AddChild(SettingGroup("Fleet name", BuildNameEditor()));

		_flag = new TextureRect
		{
			CustomMinimumSize = new Vector2(200f, 112f),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		var flagPicker = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
		flagPicker.AddThemeConstantOverride("separation", 8);
		flagPicker.AddChild(HudCycleArrow.Create(-1, 112, "Previous flag", () => CycleFlag(-1)));
		flagPicker.AddChild(_flag);
		flagPicker.AddChild(HudCycleArrow.Create(1, 112, "Next flag", () => CycleFlag(1)));
		identity.AddChild(SettingGroup("Fleet flag", flagPicker));
		return content;
	}

	private Control BuildNameEditor()
	{
		_nameDisplay = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};
		_nameDisplay.AddThemeFontSizeOverride("font_size", 22);
		_nameDisplay.AddThemeColorOverride("font_color", HudPalettes.PurpleRed.Primary);
		var field = HudWidgets.CreateIdentityField("", "Fleet name", 32, 260);
		field.AddThemeFontSizeOverride("font_size", 22);
		_nameEditor = new InlineEditor(_nameDisplay, [field], 260, 44);
		_nameEditor.Saved += values =>
		{
			if (!string.IsNullOrWhiteSpace(values[0]))
				_fleetName = values[0].Trim();
			_nameDisplay.Text = _fleetName;
			_nameEditor.SetValues(HudWidgets.LimitIdentity(_fleetName, 32));
		};
		return _nameEditor;
	}

	private static Control SettingGroup(string text, Control value)
	{
		var group = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		group.AddThemeConstantOverride("separation", 8);
		var label = new Label
		{
			Text = text,
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		label.AddThemeFontSizeOverride("font_size", 22);
		value.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		group.AddChild(label);
		group.AddChild(value);
		return group;
	}

	public bool IsOpen => _shell.IsOpen;

	public void Open(bool tutorialsEnabled)
	{
		if (IsOpen)
			return;

		_previousFocus = GetViewport().GuiGetFocusOwner();
		_fleetName = $"{FleetAdjectives[Random.Shared.Next(FleetAdjectives.Length)]} {FleetNouns[Random.Shared.Next(FleetNouns.Length)]}";
		_nameDisplay.Text = _fleetName;
		_nameEditor.SetValues(_fleetName);
		_tutorial.Value = tutorialsEnabled;
		_error.Text = "";
		_flagIndex = Random.Shared.Next(FleetFlagAssets.All.Count);
		ShowFlag();
		_shell.SetDismissOnBackdropClick(false);
		_shell.Open("New game");
		_shell.CloseAnchor.GrabFocus();
	}

	public void ShowError(string message) => _error.Text = message;

	private void RequestStart()
	{
		var handler = StartRequested
			?? throw new InvalidOperationException("A new-game start handler is required.");
		handler(new Selection(
			Difficulties[_difficultyIndex].Multiplier,
			_tutorial.Value,
			_fleetName,
			FleetFlagAssets.All[_flagIndex].Id));
	}

	private void CycleDifficulty(int direction)
	{
		_difficultyIndex = (_difficultyIndex + direction + Difficulties.Length) % Difficulties.Length;
		_difficultyLabel.Text = Difficulties[_difficultyIndex].Name;
	}

	private void CycleFlag(int direction)
	{
		_flagIndex = (_flagIndex + direction + FleetFlagAssets.All.Count) % FleetFlagAssets.All.Count;
		ShowFlag();
	}

	private void ShowFlag()
	{
		var flag = FleetFlagAssets.All[_flagIndex];
		_flag.Texture = flag.LoadTexture();
		_flag.TooltipText = flag.Name;
	}

	private void FitPanel()
	{
		var viewport = GetViewportRect().Size;
		_shell.SetPanelMinimumSize(new Vector2(
			Mathf.Max(64f, Mathf.Min(780f, viewport.X - 40f)),
			Mathf.Max(64f, Mathf.Min(620f, viewport.Y - 40f))));
	}
}
