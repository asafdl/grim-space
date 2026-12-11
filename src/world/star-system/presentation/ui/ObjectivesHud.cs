using Godot;
using GrimSpace.Components;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Objectives;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

public partial class ObjectivesHud : MarginContainer
{
	private const int ObjectiveTitleFontSize = 20;
	private const int ObjectiveSummaryFontSize = 18;
	private const float TransientBadgeHoldSeconds = 4f;
	private const float TransientBadgeFadeSeconds = 1.5f;
	private const float ExpandSeconds = 0.36f;
	private const float BodyTopSpacing = 4f;

	private static readonly Color NewBadgeColor = HudPalettes.BlueCyan.Secondary;
	private static readonly Color CompletedBadgeColor = HudPalettes.BlueCyan.Primary;
	private static readonly Color FailedBadgeColor = HudPalettes.PurpleRed.Highlight;

	private VBoxContainer _entriesHost = null!;
	private Label _headerCountLabel = null!;
	private CompactConfirmationPopup _dismissPopup = null!;
	private readonly Dictionary<string, EntryView> _entries = new(StringComparer.Ordinal);
	private readonly HashSet<string> _lingeringObjectiveIds = new(StringComparer.Ordinal);
	private readonly HashSet<string> _newObjectiveIds = new(StringComparer.Ordinal);
	private readonly Dictionary<string, DeadlineBadge> _deadlineBadges = new(StringComparer.Ordinal);
	private string _lastSignature = "";
	private int _activeObjectiveCount;
	private string? _dismissContractId;
	private EntryView? _firstEntry;
	private EntryView? _hoveredEntry;
	private Vector2 _lastHoverMousePos;
	private bool _awaitingMouseMoveToUnhover;

	public event Action<string>? LandmarkLinkClicked;
	public event Action<string>? DismissRequested;

	public bool TryGetFirstEntryScreenPosition(out Vector2 position)
	{
		position = default;
		if (!IsInsideTree() || _entriesHost is null || _entriesHost.GetChildCount() == 0)
			return false;

		var entry = _entriesHost.GetChild<Control>(0);
		if (!GodotObject.IsInstanceValid(entry) || !entry.IsVisibleInTree())
			return false;

		var rect = entry.GetGlobalRect();
		if (rect.Size.X <= 0f || rect.Size.Y <= 0f)
			return false;

		position = rect.Position;
		return true;
	}

	public override void _Ready()
	{
		ConfigureChrome();
		Build();
	}

	public override void _Input(InputEvent @event)
	{
		if (!_awaitingMouseMoveToUnhover || @event is not InputEventMouseMotion)
			return;

		var mousePos = GetGlobalMousePosition();
		if (mousePos.DistanceSquaredTo(_lastHoverMousePos) < 4f)
			return;

		_awaitingMouseMoveToUnhover = false;
		if (_hoveredEntry is null
			|| !GodotObject.IsInstanceValid(_hoveredEntry.Panel)
			|| !_hoveredEntry.Panel.GetGlobalRect().HasPoint(mousePos))
		{
			_hoveredEntry = null;
			RefreshExpansionState(animate: true);
		}
	}

	public void Sync(IReadOnlyList<ActiveObjective> objectives)
	{
		var signature = BuildSignature(objectives);
		if (signature != _lastSignature)
		{
			_lastSignature = signature;
			RebuildActiveEntries(objectives);
		}
		else
			SyncDeadlineBadges(objectives);

		_activeObjectiveCount = objectives.Count;
		RefreshListChrome();
		if (_dismissContractId is not null
			&& !objectives.Any(objective => objective.Id == _dismissContractId))
			CloseDismissConfirmation();
	}

	public void NotifyContractStateChanged(string objectiveId, EContractStatus status)
	{
		if (!_entries.TryGetValue(objectiveId, out var entry))
			return;

		string text;
		Color color;
		var terminal = false;
		switch (status)
		{
			case EContractStatus.Active:
				text = "NEW";
				color = NewBadgeColor;
				break;
			case EContractStatus.Completed:
				text = "COMPLETED";
				color = CompletedBadgeColor;
				terminal = true;
				break;
			case EContractStatus.Failed:
				text = "FAILED";
				color = FailedBadgeColor;
				terminal = true;
				break;
			default:
				return;
		}

		if (status == EContractStatus.Active)
		{
			_newObjectiveIds.Add(objectiveId);
			RefreshExpansionState(animate: false);
		}
		else if (terminal)
		{
			_entries.Remove(objectiveId);
			_deadlineBadges.Remove(objectiveId);
			_newObjectiveIds.Remove(objectiveId);
			_lingeringObjectiveIds.Add(objectiveId);
			if (_hoveredEntry == entry)
			{
				_hoveredEntry = null;
				_awaitingMouseMoveToUnhover = false;
			}
			if (_firstEntry == entry)
				_firstEntry = null;
			if (entry.Dismiss is not null && GodotObject.IsInstanceValid(entry.Dismiss))
				entry.Dismiss.QueueFree();
		}

		var badge = new Label
		{
			Text = text,
			MouseFilter = MouseFilterEnum.Ignore,
			ThemeTypeVariation = HudStyles.InformativeItemTitleLabelType,
		};
		badge.AddThemeColorOverride("font_color", color);
		entry.Row.AddChild(badge);

		var tween = CreateTween();
		tween.TweenInterval(TransientBadgeHoldSeconds);
		tween.TweenProperty(
			terminal ? (Control)entry.Panel : badge,
			"modulate:a",
			0f,
			TransientBadgeFadeSeconds);
		tween.Finished += () =>
		{
			if (!terminal)
			{
				if (GodotObject.IsInstanceValid(badge))
					badge.QueueFree();
				if (_newObjectiveIds.Remove(objectiveId))
					RefreshExpansionState(animate: true);
				return;
			}

			_lingeringObjectiveIds.Remove(objectiveId);
			if (GodotObject.IsInstanceValid(entry.Panel))
				entry.Panel.QueueFree();
			RefreshListChrome();
		};
	}

	private void ConfigureChrome()
	{
		// Anchors. A code-created control ignores anchor presets until this is set.
		LayoutMode = 1;
		SetAnchorsPreset(LayoutPreset.TopRight);
		AnchorLeft = 1f;
		AnchorRight = 1f;
		OffsetLeft = 0f;
		OffsetRight = 0f;
		OffsetTop = 0f;
		OffsetBottom = 0f;
		GrowHorizontal = GrowDirection.Begin;
		GrowVertical = GrowDirection.End;
		MouseFilter = MouseFilterEnum.Ignore;

		AddThemeConstantOverride("margin_top", 48);
		AddThemeConstantOverride("margin_right", HudStyles.Margin);
	}

	private void Build()
	{
		var shell = HudWidgets.CreateInformativeListPanel(
			"ACTIVE OBJECTIVES",
			HudStyles.ObjectivesHudPanelType,
			includeCounter: true);
		shell.Root.CustomMinimumSize = new Vector2(HudStyles.ObjectivesHudPanelWidth, 0);
		AddChild(shell.Root);
		_headerCountLabel = shell.HeaderBadge!;

		_entriesHost = new VBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeListVBoxType,
		};
		shell.Body.AddChild(_entriesHost);

		_dismissPopup = new CompactConfirmationPopup();
		_dismissPopup.PopupHide += OnDismissPopupHide;
		AddChild(_dismissPopup);
	}

	private void RebuildActiveEntries(IReadOnlyList<ActiveObjective> objectives)
	{
		foreach (var entry in _entries.Values)
			entry.Panel.QueueFree();
		_entries.Clear();
		_deadlineBadges.Clear();
		_firstEntry = null;
		_hoveredEntry = null;
		_awaitingMouseMoveToUnhover = false;

		for (var index = 0; index < objectives.Count; index++)
		{
			var entry = CreateEntry(objectives[index], index + 1);
			if (index == 0)
				_firstEntry = entry;
			_entries[objectives[index].Id] = entry;
			_entriesHost.AddChild(entry.Panel);
		}

		RefreshExpansionState(animate: false);
	}

	private void OnEntryMouseEntered(EntryView entry)
	{
		if (!_entries.ContainsValue(entry))
			return;

		_hoveredEntry = entry;
		_lastHoverMousePos = GetGlobalMousePosition();
		_awaitingMouseMoveToUnhover = false;
		RefreshExpansionState(animate: true);
	}

	private void OnEntryMouseExited(EntryView entry)
	{
		if (_hoveredEntry != entry
			|| !GodotObject.IsInstanceValid(entry.Panel)
			|| !entry.Panel.IsInsideTree())
			return;

		var mousePos = GetGlobalMousePosition();
		if (entry.Panel.GetGlobalRect().HasPoint(mousePos))
			return;

		if (mousePos.DistanceSquaredTo(_lastHoverMousePos) < 4f)
		{
			_awaitingMouseMoveToUnhover = true;
			return;
		}

		_hoveredEntry = null;
		_awaitingMouseMoveToUnhover = false;
		RefreshExpansionState(animate: true);
	}

	private void RefreshExpansionState(bool animate)
	{
		EntryView? held = null;
		if (_dismissContractId is not null)
			_entries.TryGetValue(_dismissContractId, out held);

		var active = held ?? _hoveredEntry ?? _firstEntry;
		foreach (var (id, entry) in _entries)
			entry.SetExpanded(entry == active || _newObjectiveIds.Contains(id), animate);
	}

	private void RefreshListChrome()
	{
		var visibleEntries = _activeObjectiveCount + _lingeringObjectiveIds.Count;
		_entriesHost.Visible = visibleEntries > 0;
		_headerCountLabel.Text = $"{_activeObjectiveCount:D2}";
	}

	private EntryView CreateEntry(ActiveObjective objective, int index)
	{
		var panel = new PanelContainer
		{
			MouseFilter = MouseFilterEnum.Stop,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeListItemPanelType,
		};

		var row = new HBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeListItemHBoxType,
		};
		panel.AddChild(row);

		row.AddChild(new ColorRect
		{
			Color = ObjectivePresentationPolicy.AccentColor(objective.Kind),
			CustomMinimumSize = new Vector2(5, 0),
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsVertical = SizeFlags.ExpandFill,
		});
		row.AddChild(new Label
		{
			Text = $"{index:D2}",
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			ThemeTypeVariation = HudStyles.InformativeItemIndexLabelType,
		});

		var details = new VBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
		};
		details.AddThemeConstantOverride("separation", 0);
		row.AddChild(details);

		var titleRow = new HBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		titleRow.AddThemeConstantOverride("separation", 8);
		var title = new Label
		{
			Text = objective.Title.ToUpperInvariant(),
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			ThemeTypeVariation = HudStyles.InformativeItemTitleLabelType,
		};
		title.AddThemeFontSizeOverride("font_size", ObjectiveTitleFontSize);
		titleRow.AddChild(title);
		if (objective.Deadline is { } deadline)
		{
			var deadlineBadge = new DeadlineBadge { SizeFlagsVertical = SizeFlags.ShrinkCenter };
			deadlineBadge.Sync(deadline);
			_deadlineBadges[objective.Id] = deadlineBadge;
			titleRow.AddChild(deadlineBadge);
		}
		details.AddChild(titleRow);

		var bodyClip = new Control
		{
			ClipContents = true,
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		details.AddChild(bodyClip);

		var bodyRow = new HBoxContainer
		{
			AnchorLeft = 0f,
			AnchorRight = 1f,
			AnchorTop = 0f,
			AnchorBottom = 0f,
			OffsetTop = BodyTopSpacing,
			OffsetBottom = BodyTopSpacing,
			MouseFilter = MouseFilterEnum.Ignore,
			ThemeTypeVariation = HudStyles.InformativeListItemHBoxType,
		};
		bodyClip.AddChild(bodyRow);

		var summary = new RichTextLabel
		{
			BbcodeEnabled = true,
			Text = objective.Summary.ToBbcode(),
			FitContent = true,
			ScrollActive = false,
			SelectionEnabled = false,
			ContextMenuEnabled = false,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeItemDescriptionRichTextLabelType,
			MetaUnderlined = true,
		};
		summary.AddThemeFontSizeOverride("normal_font_size", ObjectiveSummaryFontSize);
		summary.MetaClicked += metadata => OnSummaryMetaClicked(metadata);
		bodyRow.AddChild(summary);

		if (ObjectivePresentationPolicy.ShowsReward(objective.Source)
			&& !objective.Reward.IsEmpty)
		{
			var reward = ResourceRewardDisplay.CreateCompact(objective.Reward);
			reward.SizeFlagsVertical = SizeFlags.ShrinkCenter;
			bodyRow.AddChild(reward);
		}

		Button? dismiss = null;
		if (ObjectivePresentationPolicy.CanDismiss(objective.Source))
		{
			dismiss = new Button
			{
				Text = "×",
				CustomMinimumSize = new Vector2(36, 36),
				FocusMode = FocusModeEnum.None,
				MouseFilter = MouseFilterEnum.Ignore,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				ThemeTypeVariation = "MapIconButton",
			};
			HudTooltipCard.SetTooltip(
				dismiss,
				ObjectivePresentationPolicy.DismissTooltip(objective.Source));
			dismiss.Pressed += () => RequestDismissConfirmation(objective.Id, dismiss);
			bodyRow.AddChild(dismiss);
		}

		var entry = new EntryView(panel, row, bodyClip, bodyRow, summary, dismiss);
		panel.MouseEntered += () => OnEntryMouseEntered(entry);
		panel.MouseExited += () => Callable.From(() => OnEntryMouseExited(entry)).CallDeferred();
		return entry;
	}

	private void SyncDeadlineBadges(IReadOnlyList<ActiveObjective> objectives)
	{
		foreach (var objective in objectives)
		{
			if (objective.Deadline is { } deadline
				&& _deadlineBadges.TryGetValue(objective.Id, out var badge))
				badge.Sync(deadline);
		}
	}

	private sealed class EntryView
	{
		private readonly Control _bodyClip;
		private readonly HBoxContainer _bodyRow;
		private readonly RichTextLabel _summary;
		private bool _expanded;
		private Tween? _tween;

		public PanelContainer Panel { get; }
		public HBoxContainer Row { get; }
		public Button? Dismiss { get; }

		public EntryView(
			PanelContainer panel,
			HBoxContainer row,
			Control bodyClip,
			HBoxContainer bodyRow,
			RichTextLabel summary,
			Button? dismiss)
		{
			Panel = panel;
			Row = row;
			_bodyClip = bodyClip;
			_bodyRow = bodyRow;
			_summary = summary;
			Dismiss = dismiss;
			_bodyRow.MinimumSizeChanged += () =>
			{
				if (_expanded && _tween is null)
					_bodyClip.CustomMinimumSize = new Vector2(0f, _bodyRow.GetCombinedMinimumSize().Y + BodyTopSpacing);
			};
		}

		public void SetExpanded(bool expanded, bool animate)
		{
			if (!Panel.IsInsideTree() || (_expanded == expanded && _tween is null))
				return;

			_expanded = expanded;
			_tween?.Kill();
			_tween = null;

			_summary.MouseFilter = expanded ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
			if (Dismiss is not null && GodotObject.IsInstanceValid(Dismiss))
			{
				Dismiss.MouseFilter = expanded ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
				Dismiss.FocusMode = expanded ? FocusModeEnum.All : FocusModeEnum.None;
			}

			var targetHeight = expanded ? _bodyRow.GetCombinedMinimumSize().Y + BodyTopSpacing : 0f;
			var targetAlpha = expanded ? 1f : 0f;

			if (!animate)
			{
				_bodyClip.CustomMinimumSize = new Vector2(0f, targetHeight);
				_bodyClip.Modulate = new Color(1f, 1f, 1f, targetAlpha);
				return;
			}

			_tween = Panel.CreateTween()
				.SetParallel(true)
				.SetTrans(Tween.TransitionType.Cubic)
				.SetEase(Tween.EaseType.Out);
			_tween.TweenProperty(_bodyClip, "custom_minimum_size:y", targetHeight, ExpandSeconds);
			_tween.TweenProperty(_bodyClip, "modulate:a", targetAlpha, ExpandSeconds);
			_tween.Chain().TweenCallback(Callable.From(() => _tween = null));
		}
	}

	private sealed partial class DeadlineBadge : PanelContainer
	{
		private readonly Label _value;
		private int _ticksRemaining = -1;
		private bool _warning;
		private bool _initialized;

		public DeadlineBadge()
		{
			MouseFilter = MouseFilterEnum.Ignore;
			SizeFlagsHorizontal = SizeFlags.ShrinkBegin;

			var content = new HBoxContainer
			{
				MouseFilter = MouseFilterEnum.Ignore,
			};
			content.AddThemeConstantOverride("separation", 6);
			AddChild(content);

			content.AddChild(new Label
			{
				Text = "DEADLINE",
				MouseFilter = MouseFilterEnum.Ignore,
				ThemeTypeVariation = HudStyles.ObjectiveDeadlineCaptionLabelType,
			});

			_value = new Label
			{
				MouseFilter = MouseFilterEnum.Ignore,
				ThemeTypeVariation = HudStyles.ObjectiveDeadlineValueLabelType,
			};
			content.AddChild(_value);
		}

		public void Sync(ObjectiveDeadline deadline)
		{
			if (_initialized && _ticksRemaining == deadline.TicksRemaining)
				return;

			_ticksRemaining = deadline.TicksRemaining;
			_value.Text = $"T-{deadline.TicksRemaining:D4}";

			var warning = deadline.TicksRemaining <= 10;
			if (_initialized && _warning == warning)
				return;

			_initialized = true;
			_warning = warning;
			ThemeTypeVariation = warning
				? HudStyles.ObjectiveDeadlineWarningPanelType
				: HudStyles.ObjectiveDeadlinePanelType;
			_value.ThemeTypeVariation = warning
				? HudStyles.ObjectiveDeadlineWarningValueLabelType
				: HudStyles.ObjectiveDeadlineValueLabelType;
		}
	}

	private void RequestDismissConfirmation(string contractId, Control anchor)
	{
		_dismissContractId = contractId;
		RefreshExpansionState(animate: false);
		_dismissPopup.Request(
			anchor,
			() =>
			{
				_dismissContractId = null;
				DismissRequested?.Invoke(contractId);
			});
	}

	private void OnDismissPopupHide()
	{
		_dismissContractId = null;
		if (_hoveredEntry is not null
			&& (!GodotObject.IsInstanceValid(_hoveredEntry.Panel)
				|| !_hoveredEntry.Panel.GetGlobalRect().HasPoint(GetGlobalMousePosition())))
		{
			_hoveredEntry = null;
			_awaitingMouseMoveToUnhover = false;
		}
		RefreshExpansionState(animate: true);
	}

	private void CloseDismissConfirmation()
	{
		_dismissContractId = null;
		_dismissPopup.Hide();
	}

	private void OnSummaryMetaClicked(Variant metadata)
	{
		if (metadata.VariantType != Variant.Type.String)
		{
			GD.PushError($"ObjectivesHud received unsupported link metadata type '{metadata.VariantType}'.");
			return;
		}

		LandmarkLinkClicked?.Invoke(metadata.AsString());
	}

	private static string BuildSignature(IReadOnlyList<ActiveObjective> objectives)
	{
		if (objectives.Count == 0)
			return string.Empty;

		return string.Join(
			'\n',
			objectives.Select(FormatObjectiveSignature));
	}

	private static string FormatObjectiveSignature(ActiveObjective objective)
	{
		var summarySignature = objective.Summary switch
		{
			ObjectiveSummaryContent.Plain plain => $"plain:{plain.Text}",
			ObjectiveSummaryContent.NearLandmark near =>
				$"near:{near.Prefix}{near.LandmarkPoiId}:{near.LandmarkDisplayName}{near.Suffix}",
			ObjectiveSummaryContent.RouteBetweenLandmarks route =>
				$"route:{route.Prefix}" +
				$"{route.LandmarkAPoiId}:{route.LandmarkADisplayName}" +
				$"{route.Connector}" +
				$"{route.LandmarkBPoiId}:{route.LandmarkBDisplayName}" +
				$"{route.Suffix}",
			ObjectiveSummaryContent.RouteAmongLandmarks route =>
				$"triangle:{route.Prefix}" +
				$"{route.LandmarkAPoiId}:{route.LandmarkADisplayName}" +
				$"{route.ConnectorAB}" +
				$"{route.LandmarkBPoiId}:{route.LandmarkBDisplayName}" +
				$"{route.ConnectorBC}" +
				$"{route.LandmarkCPoiId}:{route.LandmarkCDisplayName}" +
				$"{route.Suffix}",
			_ => "unknown",
		};
		var rewardSignature = string.Join(
			',',
			objective.Reward
				.OrderBy(entry => entry.Key)
				.Select(entry => $"{entry.Key}:{entry.Value}"));
		var deadlineSignature = objective.Deadline is { } deadline
			? $"{deadline.Tick}"
			: "none";
		return $"{objective.Source}:{objective.Kind}:{objective.Id}:{objective.Title}:{summarySignature}:" +
			$"{rewardSignature}:{deadlineSignature}";
	}
}
