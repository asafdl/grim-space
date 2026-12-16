using Godot;
using GrimSpace.Components;

namespace GrimSpace.Battle.Presentation.Ui;

public sealed partial class TurnFlowBar : Control
{
	public const double HandoffSeconds = 0.7;
	private readonly CenteredCarousel _carousel;
	private readonly TurnFlowDivider[] _turnDividers =
		new TurnFlowDivider[CenteredCarousel.VisibleSlots + 1];
	private IReadOnlyList<TurnFlowEntry> _timeline = [];
	private Control? _turnGate;
	private Tween? _turnFade;
	private bool _playerPlanning;

	public event Action<string>? UnitClicked;
	public bool IsAnimating => _carousel.IsAnimating;

	public TurnFlowBar()
	{
		MouseFilter = MouseFilterEnum.Stop;
		_carousel = new CenteredCarousel();
		CustomMinimumSize = _carousel.CustomMinimumSize;
		_carousel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_carousel.ItemClicked += unitId => UnitClicked?.Invoke(unitId);
		_carousel.IndexChanged += _ => UpdateTurnDividers();
		AddChild(_carousel);

		for (var gap = 0; gap < _turnDividers.Length; gap++)
		{
			var divider = new TurnFlowDivider();
			_carousel.AddMovingOverlay(divider);
			_turnDividers[gap] = divider;
		}
	}

	internal void EnableTurnGrouping()
	{
		if (_turnGate is not null)
			return;

		_turnGate = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_turnGate.Draw += DrawTurnGate;
		_carousel.AddMovingOverlay(_turnGate);
		_carousel.ItemOpacity = index => (TurnAt(index) - TurnAt(_carousel.HighlightedIndex)) switch
		{
			< 0 => 0.24f,
			> 0 => 0.55f,
			_ => 1f,
		};
		foreach (var divider in _turnDividers)
			divider.HideDivider();
	}

	internal void SetPlayerPlanning(bool planning)
	{
		if (_playerPlanning == planning)
			return;

		_playerPlanning = planning;
		if (_turnGate is not null)
			UpdateTurnDividers();
	}

	private int TurnAt(int index) => TurnFlowTimeline.CompletedTurnsToLeft(_timeline, index - 1) + 1;

	private void DrawTurnGate()
	{
		if (_timeline.Count == 0 || _turnGate is null)
			return;

		var turn = TurnAt(_carousel.HighlightedIndex);
		for (var gap = -1; gap < CenteredCarousel.VisibleSlots; gap++)
		{
			var index = _carousel.ItemIndexForSlot(gap);
			var before = index >= 0 && index < _timeline.Count && TurnAt(index) == turn;
			var after = index >= -1 && index + 1 < _timeline.Count && TurnAt(index + 1) == turn;
			if (before == after)
				continue;

			var top = _carousel.GapMarkerPosition(gap) + Vector2.Right;
			var bottom = top + Vector2.Down * (CenteredCarousel.SlotSize + 8);
			var tip = Vector2.Right * (after ? 12 : -12);
			_turnGate.DrawPolyline([top + tip, top, bottom, bottom + tip], HudPalettes.BlueCyan.Secondary, 2);
		}
	}

	public override void _Draw()
	{
		if (_turnGate is not { Visible: true } || _timeline.Count == 0)
			return;

		var turn = TurnAt(_carousel.HighlightedIndex);
		var first = _carousel.ItemIndexForSlot(0);
		var start = Mathf.Max(first, 0);
		var end = Mathf.Min(first + CenteredCarousel.VisibleSlots, _timeline.Count);
		while (start < end && TurnAt(start) != turn)
			start++;
		while (end > start && TurnAt(end - 1) != turn)
			end--;
		if (start == end)
			return;
		var pitch = CenteredCarousel.SlotSize + CenteredCarousel.Separation;
		var center = Size.X / 2 + ((start + end - 1) * 0.5f - first - CenteredCarousel.CenterSlot) * pitch;
		DrawString(ThemeDB.FallbackFont, new Vector2(center - 50, -6), BattleHudCopy.Turn(turn).ToUpperInvariant(),
			HorizontalAlignment.Center, 100, 13, HudPalettes.BlueCyan.Secondary);
	}

	public void SetTimeline(IReadOnlyList<TurnFlowEntry> timeline)
	{
		if (_timeline.SequenceEqual(timeline))
			return;

		_timeline = timeline;
		_carousel.SetItems(timeline
			.Select(entry => entry.UnitId is null
				? null
				: new CenteredCarouselEntry(entry.UnitId, entry.UnitId))
			.ToArray());
		UpdateTurnDividers();
	}

	public void SetPortraitResolver(Func<string, Texture2D?> portraitFor) =>
		_carousel.SetIconResolver(portraitFor);

	public void SetPortraitTintResolver(Func<string, Color> portraitTintFor) =>
		_carousel.SetIconTintResolver(portraitTintFor);

	public void SetUnitVisualResolver(Func<string, Control?> visualFor) =>
		_carousel.SetItemVisualResolver(visualFor);

	public void SetIndex(int index, bool changeActive = true)
	{
		_carousel.SetIndex(index, changeActive);
		UpdateTurnDividers();
	}

	public void AnimateHandoff(int index, Action? completed = null, double speed = 1)
	{
		if (_turnGate is null)
		{
			_carousel.AnimateHandoff(index, HandoffSeconds / speed, completed);
			return;
		}
		_carousel.AnimateHandoff(index, HandoffSeconds / speed, () =>
		{
			UpdateTurnDividers();
			completed?.Invoke();
		});
		UpdateTurnDividers();
	}

	private void UpdateTurnDividers()
	{
		if (_turnGate is not null)
		{
			if (!_playerPlanning || IsAnimating)
			{
				_turnFade?.Kill();
				_turnFade = null;
				_turnGate.Hide();
			}
			else if (!_turnGate.Visible)
			{
				_turnGate.SelfModulate = SelfModulate = new Color(1, 1, 1, 0);
				_turnGate.Show();
				_turnFade = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				_turnFade.TweenProperty(_turnGate, "self_modulate:a", 1f, 1.0);
				_turnFade.TweenProperty(this, "self_modulate:a", 1f, 1.0);
			}
			_turnGate.QueueRedraw();
			QueueRedraw();
			return;
		}
		for (var gap = 0; gap < _turnDividers.Length; gap++)
		{
			var visibleGap = gap - 1;
			var activationIndex = _carousel.ItemIndexForSlot(visibleGap);
			var show = TurnFlowTimeline.HasDividerAfter(_timeline, activationIndex);
			if (!show)
			{
				_turnDividers[gap].HideDivider();
				continue;
			}

			_turnDividers[gap].ShowAt(
				_carousel.GapMarkerPosition(visibleGap),
				TurnFlowTimeline.CompletedTurnsToLeft(_timeline, activationIndex));
		}
	}
}
