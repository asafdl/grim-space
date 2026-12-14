using Godot;
using GrimSpace.Application;
using GrimSpace.Core.Log;

namespace GrimSpace.Presentation.Menu;

public partial class StartMenu : Control
{
	private const string IntroScenePath = "res://scenes/intro.tscn";
	private const string DiscordInviteUrl = "https://discord.gg/dMPX9SH3Dd";
	private const string MenuHoverSfxPath = "res://assets/sfx/ui/menu_hover_click.wav";
	private static readonly string[] LoadingMessages =
	[
		"Lighting galaxy on fire...",
		"Scrapping all rust boxes...",
		"Cooking neuro-drugs...",
		"Counting suspicious oxygen tanks...",
		"Polishing the escape pods...",
		"Hunting down any remaining humans...",
		"Grooming Syndi's beard..."
	];

	private Control _menuColumn = null!;
	private GameSettingsMenu _settingsMenu = null!;
	private NewGameSetupMenu _newGameSetup = null!;
	private CanvasLayer _newGameSetupLayer = null!;
	private Control _loadingOverlay = null!;
	private Control _loadingGear = null!;
	private Label _loadingLabel = null!;
	private int _loadingMessageIndex = -1;
	private double _loadingMessageNextChangeAt;
	private Button _newGameButton = null!;
	private Button _continueButton = null!;
	private AudioStreamPlayer _menuHoverSfx = null!;
	private MenuBattleBackdrop _backdrop = null!;
	private bool _startingRun;
	private bool _backgroundFailed;

	public override void _EnterTree()
	{
		var tree = GetTree();
		tree.AutoAcceptQuit = false;
		tree.Root.CloseRequested += FastQuit;
	}

	public override void _Ready()
	{
		MenuUi.ApplyTheme(this);
		GetNode<Label>("%VersionLabel").Text = $"v{GameVersion.Display}";

		_menuColumn = GetNode<Control>("%MenuColumn");
		_settingsMenu = GetNode<GameSettingsMenu>("%SettingsOverlay");
		_settingsMenu.CloseRequested += _settingsMenu.Hide;
		_newGameSetupLayer = new CanvasLayer { Layer = 161 };
		AddChild(_newGameSetupLayer);
		_newGameSetup = new NewGameSetupMenu();
		_newGameSetup.StartRequested += OnStartRun;
		_newGameSetupLayer.AddChild(_newGameSetup);
		_loadingOverlay = GetNode<Control>("%LoadingOverlay");
		_loadingGear = GetNode<Control>("%LoadingGear");
		_loadingLabel = GetNode<Label>("%LoadingLabel");
		SetLoadingMessage();
		_backdrop = GetNode<MenuBattleBackdrop>("BattleBackdrop");
		_backdrop.InitialBackdropRendered += OnInitialBackdropRendered;
		_backdrop.BattlePlaybackRendered += PrepareFirstScene;
		_backdrop.PreparationFailed += OnPreparationFailed;
		_loadingOverlay.Visible = !_backdrop.IsInitialBackdropReady;

		_newGameButton = GetNode<Button>("%NewGame");
		_continueButton = GetNode<Button>("%Continue");
		_continueButton.Disabled = !Session.Instance.HasSaveGame;
		_menuHoverSfx = new AudioStreamPlayer
		{
			Stream = GD.Load<AudioStream>(MenuHoverSfxPath)
				?? throw new InvalidOperationException($"Could not load SFX '{MenuHoverSfxPath}'."),
			Bus = AudioBuses.Sfx,
		};
		AddChild(_menuHoverSfx);
		foreach (var child in _menuColumn.GetChildren())
		{
			if (child is Button button)
				button.MouseEntered += () => PlayMenuHoverSfx(button);
		}

		GetNode<Button>("%PlayIntro").Pressed += OnPlayIntro;
		_newGameButton.Pressed += OnNewGame;
		_continueButton.Pressed += OnContinue;
		GetNode<Button>("%Settings").Pressed += _settingsMenu.Open;
		GetNode<Button>("%Quit").Pressed += FastQuit;
		var discord = GetNode<TextureButton>("%Discord");
		discord.MouseDefaultCursorShape = CursorShape.PointingHand;
		discord.Pressed += OnDiscordPressed;

		GameLog.Log($"[Menu startup] controls wired: engine elapsed {Time.GetTicksUsec() / 1000.0:F1} ms.");
	}

	public override void _ExitTree()
	{
		var tree = GetTree();
		tree.Root.CloseRequested -= FastQuit;
		tree.AutoAcceptQuit = true;
		if (_backdrop is not null)
		{
			_backdrop.InitialBackdropRendered -= OnInitialBackdropRendered;
			_backdrop.BattlePlaybackRendered -= PrepareFirstScene;
			_backdrop.PreparationFailed -= OnPreparationFailed;
		}
	}

	// Teardown frees the menu battle on the main thread, and a run still held by Session can
	// wait on timeline GC. This screen has nothing left to write, so end the process here.
	private void FastQuit()
	{
		GetWindow().Hide();
		System.Environment.Exit(0);
	}

	private void OnInitialBackdropRendered()
	{
		if (!_startingRun && !_backgroundFailed)
			_loadingOverlay.Hide();
	}

	private void OnPreparationFailed()
	{
		_backgroundFailed = true;
		if (!_startingRun)
			RestoreMenuLoadingState();
	}

	private void PlayMenuHoverSfx(Button button)
	{
		if (!button.Disabled)
			_menuHoverSfx.Play();
	}

	private void OnPlayIntro() =>
		Session.Instance.ChangeSceneToFile(IntroScenePath);

	private static void OnDiscordPressed() =>
		OS.ShellOpen(DiscordInviteUrl);

	private void PrepareFirstScene() =>
		Session.Instance.PrepareFirstScene();

	private void OnNewGame() =>
		_newGameSetup.Open(GameSettings.ReadShowTutorials());

	private async void OnStartRun(NewGameSetupMenu.Selection selection)
	{
		var saveResult = GameSettings.SaveShowTutorials(selection.TutorialsEnabled);
		if (saveResult != Error.Ok)
		{
			_newGameSetup.ShowError("Could not save tutorial setting.");
			GD.PushError($"Could not save tutorial setting: {saveResult}");
			return;
		}

		_startingRun = true;
		_newGameSetupLayer.Visible = false;
		_newGameButton.Disabled = true;
		_menuColumn.Hide();
		_loadingOverlay.MouseFilter = MouseFilterEnum.Stop;
		_loadingGear.Show();
		_loadingOverlay.Show();
		SetLoadingMessage();
		SetProcess(true);
		try
		{
			await Session.Instance.BeginMapFromMenuAsync(
				selection.DifficultyMultiplier,
				selection.TutorialsEnabled,
				selection.FleetName,
				selection.FlagId);
		}
		catch (Exception ex)
		{
			GD.PrintErr($"Failed to start map: {ex}");
			_newGameButton.Disabled = false;
			RestoreMenuLoadingState();
			_menuColumn.Show();
			_newGameSetupLayer.Visible = true;
			_newGameSetup.ShowError("Could not start the run.");
		}
	}

	private async void OnContinue()
	{
		_startingRun = true;
		_continueButton.Disabled = true;
		_newGameButton.Disabled = true;
		_menuColumn.Hide();
		_loadingOverlay.MouseFilter = MouseFilterEnum.Stop;
		_loadingGear.Show();
		_loadingOverlay.Show();
		SetLoadingMessage();
		SetProcess(true);
		// Let the loading overlay paint and spin before the synchronous restore.
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

		var result = Session.Instance.TryLoadGame();
		if (result == GrimSpace.Run.Persistence.LoadResult.Success)
			return;

		_newGameButton.Disabled = false;
		_continueButton.Disabled = !Session.Instance.HasSaveGame;
		RestoreMenuLoadingState();
		_menuColumn.Show();
		GD.PrintErr($"Failed to load save game: {result}");
	}

	private void RestoreMenuLoadingState()
	{
		_startingRun = false;
		_loadingOverlay.MouseFilter = MouseFilterEnum.Ignore;
		_loadingOverlay.Visible = _backgroundFailed || !_backdrop.IsInitialBackdropReady;
		_loadingGear.Visible = !_backgroundFailed;
		if (_backgroundFailed)
			_loadingLabel.Text = "Menu background unavailable.";
		else
			SetLoadingMessage();
	}

	public override void _Process(double _delta)
	{
		if (!_loadingOverlay.Visible || (_backgroundFailed && !_startingRun))
			return;

		_loadingGear.Rotation += Mathf.DegToRad(90f) * (float)_delta;
		if (Time.GetTicksMsec() / 1000.0 >= _loadingMessageNextChangeAt)
			SetLoadingMessage();
	}

	private void SetLoadingMessage()
	{
		var nextIndex = Random.Shared.Next(LoadingMessages.Length);
		while (LoadingMessages.Length > 1 && nextIndex == _loadingMessageIndex)
			nextIndex = Random.Shared.Next(LoadingMessages.Length);

		_loadingMessageIndex = nextIndex;
		_loadingLabel.Text = LoadingMessages[nextIndex];
		_loadingMessageNextChangeAt = Time.GetTicksMsec() / 1000.0 + 2.5;
	}
}
