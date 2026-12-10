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

	private static readonly Color NewBadgeColor = HudPalettes.BlueCyan.Secondary;
	private static readonly Color CompletedBadgeColor = HudPalettes.BlueCyan.Primary;
	private static readonly Color FailedBadgeColor = HudPalettes.PurpleRed.Highlight;

	private VBoxContainer _entriesHost = null!;
	private Label _headerCountLabel = null!;
	private CompactConfirmationPopup _dismissPopup = null!;
	private readonly Dictionary<string, PanelContainer> _entries = new(StringComparer.Ordinal);
	private readonly HashSet<string> _lingeringObjectiveIds = new(StringComparer.Ordinal);
	private readonly Dictionary<string, DeadlineBadge> _deadlineBadges = new(StringComparer.Ordinal);
	private string _lastSignature = "";
	private int _activeObjectiveCount;
	private string? _dismissContractId;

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
		if (!_entries.TryGetValue(objectiveId, out var panel))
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

		var row = (HBoxContainer)panel.GetChild(0);
		if (terminal)
		{
			_entries.Remove(objectiveId);
			_deadlineBadges.Remove(objectiveId);
			_lingeringObjectiveIds.Add(objectiveId);
			foreach (var child in row.GetChildren())
			{
				if (child is Button)
					child.QueueFree();
			}
		}

		var badge = new Label
		{
			Text = text,
			MouseFilter = MouseFilterEnum.Ignore,
			ThemeTypeVariation = HudStyles.InformativeItemTitleLabelType,
		};
		badge.AddThemeColorOverride("font_color", color);
		row.AddChild(badge);

		var tween = CreateTween();
		tween.TweenInterval(TransientBadgeHoldSeconds);
		tween.TweenProperty(
			terminal ? panel : badge,
			"modulate:a",
			0f,
			TransientBadgeFadeSeconds);
		tween.Finished += () =>
		{
			if (!terminal)
			{
				if (GodotObject.IsInstanceValid(badge))
					badge.QueueFree();
				return;
			}

			_lingeringObjectiveIds.Remove(objectiveId);
			if (GodotObject.IsInstanceValid(panel))
				panel.QueueFree();
			RefreshListChrome();
		};
	}

	private void ConfigureChrome()
	{
		SetAnchorsPreset(LayoutPreset.TopRight);
		AnchorLeft = 1f;
		AnchorRight = 1f;
		GrowHorizontal = GrowDirection.Begin;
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
		_dismissPopup.PopupHide += () => _dismissContractId = null;
		AddChild(_dismissPopup);
	}

	private void RebuildActiveEntries(IReadOnlyList<ActiveObjective> objectives)
	{
		foreach (var panel in _entries.Values)
			panel.QueueFree();
		_entries.Clear();
		_deadlineBadges.Clear();

		for (var index = 0; index < objectives.Count; index++)
		{
			var panel = WrapEntry(CreateEntry(objectives[index], index + 1));
			_entries[objectives[index].Id] = panel;
			_entriesHost.AddChild(panel);
		}
	}

	private void RefreshListChrome()
	{
		var visibleEntries = _activeObjectiveCount + _lingeringObjectiveIds.Count;
		_entriesHost.Visible = visibleEntries > 0;
		_headerCountLabel.Text = $"{_activeObjectiveCount:D2}";
	}

	private PanelContainer WrapEntry(Control content)
	{
		var panel = new PanelContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeListItemPanelType,
		};
		panel.AddChild(content);
		return panel;
	}

	private HBoxContainer CreateEntry(ActiveObjective objective, int index)
	{
		var row = new HBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeListItemHBoxType,
		};

		row.AddChild(new ColorRect
		{
			Color = ObjectivePresentationPolicy.AccentColor(objective.Kind),
			CustomMinimumSize = new Vector2(5, 0),
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
		});

		row.AddChild(new Label
		{
			Text = $"{index:D2}",
			MouseFilter = MouseFilterEnum.Ignore,
			ThemeTypeVariation = HudStyles.InformativeItemIndexLabelType,
		});

		var details = new VBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		var title = new Label
		{
			Text = objective.Title.ToUpperInvariant(),
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeItemTitleLabelType,
		};
		title.AddThemeFontSizeOverride("font_size", ObjectiveTitleFontSize);
		details.AddChild(title);

		var summary = new RichTextLabel
		{
			BbcodeEnabled = true,
			Text = objective.Summary.ToBbcode(),
			FitContent = true,
			ScrollActive = false,
			SelectionEnabled = false,
			ContextMenuEnabled = false,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = MouseFilterEnum.Stop,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeItemDescriptionRichTextLabelType,
			MetaUnderlined = true,
		};
		summary.AddThemeFontSizeOverride("normal_font_size", ObjectiveSummaryFontSize);
		summary.MetaClicked += metadata => OnSummaryMetaClicked(metadata);
		details.AddChild(summary);
		if (objective.Deadline is { } deadline)
		{
			var deadlineBadge = new DeadlineBadge();
			deadlineBadge.Sync(deadline);
			_deadlineBadges[objective.Id] = deadlineBadge;
			details.AddChild(deadlineBadge);
		}
		row.AddChild(details);

		if (ObjectivePresentationPolicy.ShowsReward(objective.Source)
			&& !objective.Reward.IsEmpty)
			row.AddChild(ResourceRewardDisplay.CreateCompact(objective.Reward));

		if (ObjectivePresentationPolicy.CanDismiss(objective.Source))
		{
			var dismissButton = new Button
			{
				Text = "×",
				CustomMinimumSize = new Vector2(36, 36),
				FocusMode = Control.FocusModeEnum.All,
				ThemeTypeVariation = "MapIconButton",
			};
			HudTooltipCard.SetTooltip(
				dismissButton,
				ObjectivePresentationPolicy.DismissTooltip(objective.Source));
			dismissButton.Pressed += () => RequestDismissConfirmation(objective.Id, dismissButton);
			row.AddChild(dismissButton);
		}

		return row;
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
		_dismissPopup.Request(
			anchor,
			() =>
			{
				_dismissContractId = null;
				DismissRequested?.Invoke(contractId);
			});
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
