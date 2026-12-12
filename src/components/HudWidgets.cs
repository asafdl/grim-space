using System.Linq;
using System.Text;
using Godot;
using GrimSpace.Ui.Components;

namespace GrimSpace.Components;

public static class HudWidgets
{
	public const string LeaveButtonLabel = "Leave";

	public static TextEdit CreateIdentityField(string value, string label, int maxLength, float maxWidth)
	{
		var field = new TextEdit
		{
			Text = LimitIdentity(value, maxLength),
			TooltipText = $"{label}: Enter to save, Escape to cancel",
			CustomMinimumSize = new Vector2(40, 0),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			ScrollFitContentHeight = true,
			WrapMode = TextEdit.LineWrappingMode.Boundary,
			TabInputMode = false,
			CaretMultiple = false,
		};
		field.AddThemeStyleboxOverride("normal", new StyleBoxFlat
		{
			BgColor = HudPalettes.BlueCyan.Surface.Lerp(HudPalettes.BlueCyan.Border, 0.2f),
		});
		field.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		void UpdateWidth()
		{
			if (!field.IsInsideTree())
				return;

			var font = field.GetThemeFont("font");
			var fontSize = field.GetThemeFontSize("font_size");
			var width = font.GetStringSize(field.Text, fontSize: fontSize).X;
			field.CustomMinimumSize = new Vector2(
				Mathf.Clamp(Mathf.Ceil(width) + 12, 40, maxWidth),
				0);
		}

		var lastValid = field.Text;
		field.Ready += UpdateWidth;
		field.TextSet += () =>
		{
			lastValid = field.Text;
			UpdateWidth();
		};
		field.TextChanged += () =>
		{
			if (field.Text.EnumerateRunes().Count() > maxLength
				|| field.Text.EnumerateRunes().Any(rune =>
					!Rune.IsLetterOrDigit(rune) && rune.Value is not (' ' or '-')))
			{
				var line = field.GetCaretLine();
				var column = field.GetCaretColumn();
				field.Text = lastValid;
				line = Mathf.Min(line, field.GetLineCount() - 1);
				field.SetCaretLine(line);
				field.SetCaretColumn(Mathf.Min(column, field.GetLine(line).EnumerateRunes().Count()));
			}
			else
			{
				lastValid = field.Text;
			}
			UpdateWidth();
		};
		return field;
	}

	public static string LimitIdentity(string value, int maxLength) =>
		string.Concat(value.EnumerateRunes().Take(maxLength).Select(rune => rune.ToString()));

	public static Control CreateCenteredDivider(float height, Color color)
	{
		var host = new Control
		{
			CustomMinimumSize = new Vector2(2f, 0f),
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			ClipContents = true,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		host.AddChild(new ColorRect
		{
			AnchorTop = 0.5f,
			AnchorBottom = 0.5f,
			OffsetTop = -height / 2f,
			OffsetRight = 2f,
			OffsetBottom = height / 2f,
			Color = color,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		});
		return host;
	}

	public static UiButton CreateLeaveButton()
	{
		var button = new UiButton(LeaveButtonLabel, HudActionKind.Secondary, HudPalettes.BlueCyan)
		{
			FocusMode = Control.FocusModeEnum.All,
		};
		button.SetVisual(UiButtonVisual.Back);
		return button;
	}
	public static VBoxContainer CreateCardList()
	{
		var list = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		list.AddThemeConstantOverride("separation", HudStyles.HalfMargin);
		return list;
	}

	public static VBoxContainer CreateModalButtonColumn()
	{
		var column = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
		};
		column.AddThemeConstantOverride("separation", 10);
		return column;
	}

	public static UiButton CreateModalMenuButton(
		string text,
		Action onPressed,
		bool enabled = true,
		HudPalette? palette = null)
	{
		var button = new UiButton(text, HudActionKind.Secondary, palette ?? HudPalettes.BlueCyan)
		{
			Disabled = !enabled,
		};
		button.SetVisual(UiButtonVisual.WideBeveled);
		button.Pressed += onPressed;
		return button;
	}

	public static Control CreateCard(
		string title,
		IReadOnlyList<HudTextLine> rows,
		Action onPressed) =>
		CreateCard(title, rows.Select(CreateTextLine).Cast<Control>().ToArray(), onPressed);

	public static Control CreateCard(
		string title,
		IReadOnlyList<Control> rows,
		Action onPressed)
	{
		var panel = new PanelContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand,
			FocusMode = Control.FocusModeEnum.All,
		};
		HudStyles.SetPanelVariation(panel, "CardPanelContainer");

		var margin = new MarginContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		margin.AddThemeConstantOverride("margin_left", HudStyles.HalfMargin);
		margin.AddThemeConstantOverride("margin_right", HudStyles.HalfMargin);
		margin.AddThemeConstantOverride("margin_top", HudStyles.HalfMargin);
		margin.AddThemeConstantOverride("margin_bottom", HudStyles.HalfMargin);
		panel.AddChild(margin);

		var column = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		column.AddThemeConstantOverride("separation", 6);
		margin.AddChild(column);

		var titleLabel = new Label
		{
			Text = title,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = "CardTitleLabel",
		};
		column.AddChild(titleLabel);

		foreach (var row in rows)
			column.AddChild(row);

		panel.MouseEntered += () => HudStyles.SetPanelVariation(panel, "CardHoverPanelContainer");
		panel.MouseExited += () => HudStyles.SetPanelVariation(panel, "CardPanelContainer");
		panel.GuiInput += @event =>
		{
			if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
				return;

			HudStyles.SetPanelVariation(panel, "CardPressedPanelContainer");
			onPressed();
		};
		panel.FocusEntered += () => HudStyles.SetPanelVariation(panel, "CardHoverPanelContainer");

		return panel;
	}

	public static Control CreateSection(
		string heading,
		string body,
		bool scrollBody = false,
		HudTextRole bodyRole = HudTextRole.Body)
	{
		var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		HudStyles.SetPanelVariation(panel, "Section");

		var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		margin.AddThemeConstantOverride("margin_left", HudStyles.HalfMargin);
		margin.AddThemeConstantOverride("margin_right", HudStyles.HalfMargin);
		margin.AddThemeConstantOverride("margin_top", HudStyles.HalfMargin);
		margin.AddThemeConstantOverride("margin_bottom", HudStyles.HalfMargin);
		panel.AddChild(margin);

		var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		column.AddThemeConstantOverride("separation", 8);
		margin.AddChild(column);

		var headingLabel = new Label
		{
			Text = heading.ToUpperInvariant(),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = "SectionHeading",
		};
		column.AddChild(headingLabel);

		if (scrollBody)
		{
			var scroll = new ScrollContainer
			{
				CustomMinimumSize = new Vector2(0, HudStyles.BodyScrollMinHeight),
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			};
			column.AddChild(scroll);
			scroll.AddChild(CreateBodyLabel(body, bodyRole));
		}
		else
			column.AddChild(CreateBodyLabel(body, bodyRole));

		return panel;
	}

	private static Label CreateTextLine(HudTextLine row)
	{
		var label = new Label
		{
			Text = row.Text,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		HudStyles.ApplyTextRole(label, row.Role);

		if (row.ColorOverride is { } color)
			label.AddThemeColorOverride("font_color", color);

		return label;
	}

	private static Label CreateBodyLabel(string body, HudTextRole bodyRole = HudTextRole.Body)
	{
		var label = new Label
		{
			Text = body,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		HudStyles.ApplyTextRole(label, bodyRole);
		return label;
	}

	public static HudPanelView CreateInformativePanel(
		string sectionTitle,
		string? panelVariation = null,
		string? headingVariation = null,
		int outerPadding = 14)
	{
		var panel = new PanelContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			ThemeTypeVariation = panelVariation ?? HudStyles.InformativePanelType,
		};

		var column = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		column.AddThemeConstantOverride("separation", 0);
		panel.AddChild(column);

		var headerPadding = new MarginContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		headerPadding.AddThemeConstantOverride("margin_left", outerPadding);
		headerPadding.AddThemeConstantOverride("margin_right", outerPadding);
		headerPadding.AddThemeConstantOverride("margin_top", outerPadding);
		headerPadding.AddThemeConstantOverride("margin_bottom", HudStyles.HalfMargin);
		headerPadding.AddChild(CreateInformativeSectionHeader(
			sectionTitle,
			headingVariation ?? HudStyles.HudHeadingLabelType));
		column.AddChild(headerPadding);

		var bodyPadding = new MarginContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		bodyPadding.AddThemeConstantOverride("margin_left", outerPadding);
		bodyPadding.AddThemeConstantOverride("margin_right", outerPadding);
		bodyPadding.AddThemeConstantOverride("margin_top", 0);
		bodyPadding.AddThemeConstantOverride("margin_bottom", outerPadding);
		column.AddChild(bodyPadding);

		var body = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		body.AddThemeConstantOverride("separation", 0);
		bodyPadding.AddChild(body);

		return new HudPanelView(panel, body);
	}

	public static HudPanelView CreateInformativeListPanel(
		string sectionTitle,
		string outerPanelVariation,
		bool includeCounter = false)
	{
		var panel = new PanelContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			ThemeTypeVariation = outerPanelVariation,
		};

		var column = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		column.AddThemeConstantOverride("separation", 0);
		panel.AddChild(column);

		var headerPadding = new MarginContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		headerPadding.AddThemeConstantOverride("margin_left", HudStyles.InformativeListPadding);
		headerPadding.AddThemeConstantOverride("margin_right", HudStyles.InformativeListPadding);
		headerPadding.AddThemeConstantOverride("margin_top", HudStyles.InformativeListPadding);
		headerPadding.AddThemeConstantOverride("margin_bottom", HudStyles.InformativeListHeaderBottomPadding);

		var headerRow = new HBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		headerRow.AddThemeConstantOverride("separation", 8);
		headerPadding.AddChild(headerRow);

		headerRow.AddChild(new Label
		{
			Text = sectionTitle.ToUpperInvariant(),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ThemeTypeVariation = HudStyles.InformativeSectionTitleLabelType,
		});

		Label? counterLabel = null;
		if (includeCounter)
		{
			headerRow.AddChild(new Label
			{
				Text = "//",
				MouseFilter = Control.MouseFilterEnum.Ignore,
				ThemeTypeVariation = HudStyles.InformativeItemSeparatorLabelType,
			});

			counterLabel = new Label
			{
				Text = "00",
				MouseFilter = Control.MouseFilterEnum.Ignore,
				ThemeTypeVariation = HudStyles.InformativeCounterLabelType,
			};
			headerRow.AddChild(counterLabel);
		}

		column.AddChild(headerPadding);

		var dividerPadding = new MarginContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		dividerPadding.AddThemeConstantOverride("margin_left", HudStyles.InformativeListPadding);
		dividerPadding.AddThemeConstantOverride("margin_right", HudStyles.InformativeListPadding);
		dividerPadding.AddChild(CreateInformativeHairline());
		column.AddChild(dividerPadding);

		var bodyPadding = new MarginContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		bodyPadding.AddThemeConstantOverride("margin_left", HudStyles.InformativeListPadding);
		bodyPadding.AddThemeConstantOverride("margin_right", HudStyles.InformativeListPadding);
		bodyPadding.AddThemeConstantOverride("margin_top", HudStyles.HalfMargin);
		bodyPadding.AddThemeConstantOverride("margin_bottom", HudStyles.InformativeListPadding);
		column.AddChild(bodyPadding);

		var body = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.InformativeListVBoxType,
		};
		body.AddThemeConstantOverride("separation", 0);
		bodyPadding.AddChild(body);

		return new HudPanelView(panel, body, counterLabel);
	}

	private static Control CreateInformativeSectionHeader(
		string sectionTitle,
		string headingThemeType)
	{
		var row = new HBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		row.AddThemeConstantOverride("separation", 8);

		row.AddChild(new ColorRect
		{
			CustomMinimumSize = new Vector2(HudStyles.SectionAccentWidth, 20),
			Color = HudStyles.AccentCyan,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
		});

		var heading = new Label
		{
			Text = sectionTitle.ToUpperInvariant(),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = headingThemeType,
		};
		row.AddChild(heading);

		return row;
	}

	public static Control CreateInformativeHairline() =>
		new ColorRect
		{
			CustomMinimumSize = new Vector2(0, 1),
			Color = HudStyles.InformativeHairline,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};

	public static HudPanelView CreateHudPanel(string heading, HudThemeFamily family)
	{
		var panel = new PanelContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
		};
		HudStyles.SetPanelVariation(panel, HudStyles.PanelVariation(family));

		var column = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		column.AddThemeConstantOverride("separation", family == HudThemeFamily.Debug ? 6 : HudStyles.HalfMargin);
		panel.AddChild(column);

		var headingLabel = new Label
		{
			Text = heading.ToUpperInvariant(),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ThemeTypeVariation = HudStyles.HudHeadingVariation(family),
		};
		column.AddChild(headingLabel);

		var body = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		body.AddThemeConstantOverride("separation", family == HudThemeFamily.Debug ? 6 : HudStyles.HalfMargin);
		column.AddChild(body);

		return new HudPanelView(panel, body);
	}

	public static Button CreateCompactButton(string text, Action onPressed)
	{
		var button = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(0, 44),
		};
		HudStyles.StyleButton(button, HudActionKind.Secondary);
		button.Pressed += onPressed;
		return button;
	}

	public static HudBannerView CreateTopBanner(string title, string subtitle)
	{
		var panel = new PanelContainer
		{
			CustomMinimumSize = new Vector2(520, 0),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		HudStyles.SetPanelVariation(panel, "Banner");

		var content = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		content.AddThemeConstantOverride("separation", 4);
		panel.AddChild(content);

		var titleLabel = new Label
		{
			Text = title,
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ThemeTypeVariation = "BannerTitle",
		};
		content.AddChild(titleLabel);

		var subtitleLabel = new Label
		{
			Text = subtitle,
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		HudStyles.ApplyTextRole(subtitleLabel, HudTextRole.Body);
		content.AddChild(subtitleLabel);

		return new HudBannerView(panel, titleLabel, subtitleLabel);
	}

	public static Button CreateMenuButton(string text, string tooltip, Action onPressed)
	{
		var button = new Button
		{
			Text = text,
			TooltipText = tooltip,
			CustomMinimumSize = new Vector2(220, 44),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
		};
		HudStyles.StyleButton(button, HudActionKind.Secondary);
		button.Pressed += onPressed;
		return button;
	}
}
