using Godot;
using GrimSpace.Application;
using GrimSpace.Components;

namespace GrimSpace.Presentation.Intro;

public partial class IntroController : Control
{
	private const string MainScenePath = "res://scenes/main.tscn";
	private const double AutoAdvanceSeconds = 10.0;

	[Export] public IntroStory? Story { get; set; }

	private IntroSceneView _scene = null!;
	private readonly TypewriterPager _pager = new();
	private bool _advancing;

	public override void _Ready()
	{
		_scene = GetNode<IntroSceneView>("Scene");
		_scene.NextPressed += AdvancePage;
		_scene.BodyPressed += _pager.RevealCurrentPage;
		_scene.SkipPressed += SkipIntro;
		_pager.VisibleCharacterCountChanged += count => _scene.SetBodyVisibleCharacters(count);
		_pager.PageBegan += pageIndex =>
		{
			_scene.SetBackground(PageBackground(pageIndex));
			_scene.SetBodyText(Story!.Pages[pageIndex]);
			_scene.SetBodyVisibleCharacters(0);
			_scene.SetNextVisible(false);
		};
		_pager.NextPromptReady += prompt =>
		{
			_scene.SetNextVisible(true);
			_scene.SetNextText(prompt.ButtonText);
			_scene.FocusNextButton();
		};
		_pager.AutoAdvanceDue += AdvancePage;
		_pager.Completed += OnPagerCompleted;

		if (Story is null || Story.Pages.Length == 0)
		{
			Session.Instance.ChangeSceneToFile(MainScenePath);
			return;
		}

		_pager.ConfigureCharacterCounts(
			Story.Pages.Length,
			pageIndex => Story.Pages[pageIndex].Length,
			(pageIndex, pageCount) => pageIndex >= pageCount - 1 ? "Begin" : "Next",
			autoAdvanceSeconds: AutoAdvanceSeconds);
		_scene.SetNextVisible(false);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
			return;

		GetViewport().SetInputAsHandled();
		Session.Instance.ChangeSceneToFile(MainScenePath);
	}

	public override void _Process(double delta) => _pager.Tick(delta);

	private void AdvancePage()
	{
		if (_advancing)
			return;

		_advancing = true;
		_pager.Advance();
		_advancing = false;
	}

	private void OnPagerCompleted() => Session.Instance.ChangeSceneToFile(MainScenePath);

	private void SkipIntro() => Session.Instance.ChangeSceneToFile(MainScenePath);

	private Texture2D? PageBackground(int pageIndex)
	{
		var backgrounds = Story!.Backgrounds;
		if (pageIndex >= backgrounds.Length)
			return null;

		return backgrounds[pageIndex];
	}
}
