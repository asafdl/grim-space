using Godot;
using GrimSpace.Presentation.Menu;

namespace GrimSpace.Presentation;

/// <summary>Spinning gear and rotating line, drawn over a fully black scene fade.</summary>
public sealed partial class SceneLoadingIndicator : Control
{
	private const string GearPath = "res://assets/ui/loading-gear.svg";
	private const double MessageSeconds = 2.5;

	public static readonly string[] Messages =
	[
		"Lighting galaxy on fire...",
		"Scrapping all rust boxes...",
		"Cooking neuro-drugs...",
		"Counting suspicious oxygen tanks...",
		"Polishing the escape pods...",
		"Hunting down any remaining humans...",
		"Grooming Syndi's beard...",
	];

	private readonly TextureRect _gear;
	private readonly Label _label;
	private int _messageIndex = -1;
	private double _nextChangeAt;

	public SceneLoadingIndicator()
	{
		Name = "SceneLoadingIndicator";
		ProcessMode = ProcessModeEnum.Always;
		MouseFilter = MouseFilterEnum.Ignore;
		Visible = false;
		SetAnchorsPreset(LayoutPreset.FullRect);
		Theme = MenuUi.Theme;

		_gear = new TextureRect
		{
			AnchorLeft = 0.5f,
			AnchorTop = 1f,
			AnchorRight = 0.5f,
			AnchorBottom = 1f,
			OffsetLeft = -24f,
			OffsetTop = -132f,
			OffsetRight = 24f,
			OffsetBottom = -84f,
			GrowHorizontal = GrowDirection.Both,
			PivotOffset = new Vector2(24f, 24f),
			MouseFilter = MouseFilterEnum.Ignore,
			Texture = GD.Load<Texture2D>(GearPath)
				?? throw new InvalidOperationException($"Could not load '{GearPath}'."),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
		};
		AddChild(_gear);

		_label = new Label
		{
			AnchorLeft = 0.5f,
			AnchorTop = 1f,
			AnchorRight = 0.5f,
			AnchorBottom = 1f,
			OffsetLeft = -240f,
			OffsetTop = -72f,
			OffsetRight = 240f,
			OffsetBottom = -32f,
			GrowHorizontal = GrowDirection.Both,
			MouseFilter = MouseFilterEnum.Ignore,
			ThemeTypeVariation = "SubtitleLabel",
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		AddChild(_label);
	}

	public void ShowLoading()
	{
		SetMessage();
		Show();
	}

	public override void _Process(double delta)
	{
		if (!Visible)
			return;

		_gear.Rotation += Mathf.DegToRad(90f) * (float)delta;
		if (Time.GetTicksMsec() / 1000.0 >= _nextChangeAt)
			SetMessage();
	}

	private void SetMessage()
	{
		var nextIndex = Random.Shared.Next(Messages.Length);
		while (Messages.Length > 1 && nextIndex == _messageIndex)
			nextIndex = Random.Shared.Next(Messages.Length);

		_messageIndex = nextIndex;
		_label.Text = Messages[nextIndex];
		_nextChangeAt = Time.GetTicksMsec() / 1000.0 + MessageSeconds;
	}
}
