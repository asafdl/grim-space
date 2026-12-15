using Godot;
using GrimSpace.Components;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Ui.Components;
using GrimSpace.Ui.Portraits;
using GrimSpace.Units;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

public sealed partial class PilotCharacterSheetOverlay : Control
{
	private const string ShieldIconPath = "res://assets/ui/abilities/shields_up.svg";
	private const string LightningIconPath = "res://assets/ui/abilities/lightning_cannon.svg";
	private const string SalvageIconPath = "res://assets/ui/abilities/scrap_drone_swarm.svg";
	private const string BotIconPath = "res://assets/ui/abilities/repurposed-miner.svg";
	private const string DodgeIconPath = "res://assets/ui/abilities/spin.svg";
	private const string OverchargeEnginesIconPath = "res://assets/ui/abilities/yaw.svg";
	private const string ManeuverIconPath = "res://assets/ui/abilities/yaw.svg";
	private const string FrayIconPath = "res://assets/ui/abilities/focus.svg";
	private const string VoidBombIconPath = "res://assets/ui/abilities/void_bomb.svg";
	private const string HullIconPath = "res://assets/ui/battle/hull.png";
	private const string HeatIconPath = "res://assets/ui/battle/heat.png";
	private const string BetterRamIconPath = "res://assets/ui/abilities/better_ram.png";
	private const string ReactiveShieldsIconPath = "res://assets/ui/abilities/reactive_shields.png";
	private const string HealIconPath = "res://assets/ui/battle/heal.png";
	private const string CritIconPath = "res://assets/ui/battle/crit.png";
	private const string PaletteIconPath = "res://assets/ui/pilots/randomize-palette.png";
	private const int SkillNodeSize = 60;
	private const int SkillIconSize = 40;
	private const int PortraitSize = 144;
	private const int IdentityRailWidth = 204;
	private const int IdentityMaxLength = 15;

	private static readonly Color LockedColor = new("#a6a6a6");
	private readonly ModalShell _shell;
	private readonly CompactConfirmationPopup _dismissPopup;
	private string? _pilotId;
	private string? _pilotLabel;
	private Control? _inventoryView;
	private bool _inventoryVisible;

	internal Func<Pilot, Control>? IdentityRowPreview { get; set; }

	public event Action<string, EPilotSkillId>? SkillLearnRequested;
	public event Action<string, int>? PilotCycleRequested;
	public event Action<string>? DismissRequested;
	public event Action<string, string, string>? IdentityEdited;
	public event Action<string>? PaletteRandomizeRequested;
	public event Action? Closed;

	public PilotCharacterSheetOverlay()
	{
		AnchorsPreset = (int)LayoutPreset.FullRect;
		AnchorRight = 1f;
		AnchorBottom = 1f;
		GrowHorizontal = GrowDirection.Both;
		GrowVertical = GrowDirection.Both;
		MouseFilter = MouseFilterEnum.Ignore;

		_shell = new ModalShell(HudThemeFamily.Informative);
		var sheetTheme = (Theme)HudThemes.Load(HudThemeFamily.Informative).Duplicate();
		sheetTheme.SetColor("font_color", "Label", HudPalettes.BlueCyan.Primary);
		sheetTheme.SetColor("font_color", "TextEdit", HudPalettes.BlueCyan.Title);
		sheetTheme.SetColor("caret_color", "TextEdit", HudPalettes.BlueCyan.Title);
		_shell.Theme = sheetTheme;
		_shell.SetDismissVisible(true);
		_shell.Closed += () =>
		{
			_dismissPopup.Hide();
			Closed?.Invoke();
		};
		AddChild(_shell);
		_dismissPopup = new CompactConfirmationPopup();
		AddChild(_dismissPopup);
	}

	public bool IsOpen => _shell.IsOpen;

	public void SetInventoryView(Control inventoryView, bool initiallyVisible = false)
	{
		ArgumentNullException.ThrowIfNull(inventoryView);
		if (_shell.IsOpen || _inventoryView is not null
			|| inventoryView.GetParent() is not null)
			throw new InvalidOperationException("Set an unparented inventory control before opening the character sheet.");

		_inventoryView = inventoryView;
		_inventoryVisible = initiallyVisible;
		_shell.SetPanelMinimumSize(new Vector2(1360, 850));
		_shell.SetDismissOnBackdropClick(false);
	}

	public Control CloseAnchor => _shell.CloseAnchor;

	public void SetCloseRequestHandler(Func<bool> handler) => _shell.SetCloseRequestHandler(handler);

	internal void SetFooterCenterContent(Control content) => _shell.SetFooterCenterContent(content);

	public void Close()
	{
		_dismissPopup.Hide();
		_shell.Close();
	}

	public bool TryHandleInput(InputEvent @event) => _shell.TryHandleInput(@event);

	public void Open(
		Pilot pilot,
		bool canCyclePilots,
		ShipInstance? assignedShip = null,
		bool canDismiss = true,
		bool? showInventory = null)
	{
		ArgumentNullException.ThrowIfNull(pilot);
		if (showInventory is { } inventoryVisible)
			_inventoryVisible = inventoryVisible;
		_pilotId = pilot.Id;
		_pilotLabel = pilot.TaggedName;
		_dismissPopup.Hide();
		_shell.Open(_inventoryVisible ? "FLEET INVENTORY" : "Character Sheet");
		_shell.SetHeader(HudHeaderMode.Close);
		_shell.SetBackHandler(null);
		_shell.SetFooter(_inventoryView is not null && !canDismiss ? [] :
		[
			new HudAction(
				"Dismiss",
				HudActionKind.Destructive,
				ShowDismissConfirm,
				enabled: canDismiss),
		]);
		if (_inventoryView?.GetParent() is { } parent)
			parent.RemoveChild(_inventoryView);
		var body = BuildBody(pilot, canCyclePilots, assignedShip);
		_shell.SetBody(body);
		if (_inventoryView is not null)
			body.SizeFlagsVertical = SizeFlags.ExpandFill;
	}

	private void ShowDismissConfirm(BaseButton anchor)
	{
		if (_pilotId is null || _pilotLabel is null)
			return;

		var pilotId = _pilotId;
		_dismissPopup.Request(
			anchor,
			() => DismissRequested?.Invoke(pilotId),
			$"This will dismiss {_pilotLabel} from the fleet?");
	}

	private Control BuildBody(Pilot pilot, bool canCyclePilots, ShipInstance? assignedShip)
	{
		var body = new HBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
		};
		body.AddThemeConstantOverride("separation", _inventoryView is null ? 18 : 8);
		body.AddChild(BuildIdentityRail(pilot, canCyclePilots, assignedShip));
		Control divider = _inventoryView is null
			? new VSeparator()
			: HudWidgets.CreateCenteredDivider(
				440f, HudPalettes.WithAlpha(HudPalettes.BlueCyan.Secondary, 0.55f));
		body.AddChild(divider);
		var skills = BuildTree(pilot);
		skills.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		if (_inventoryView is not { } inventory)
		{
			body.AddChild(skills);
			return body;
		}
		var content = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
		};
		skills.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		var skillScroll = new ScrollContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		ModalShell.ApplyScrollBarPalette(skillScroll, HudPalettes.BlueCyan);
		var skillMargin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		skillMargin.AddThemeConstantOverride("margin_top", 8);
		skillMargin.AddChild(skills);
		skillScroll.AddChild(skillMargin);
		content.AddChild(skillScroll);
		content.AddChild(inventory);
		void SetView(bool showInventory)
		{
			if (inventory.IsInsideTree())
				skills.CustomMinimumSize = new Vector2(inventory.GetCombinedMinimumSize().X, 0);
			_inventoryVisible = showInventory;
			skillScroll.Visible = !_inventoryVisible;
			inventory.Visible = _inventoryVisible;
			_shell.SetBodyScrollingEnabled(false);
			_shell.SetHeader(
				HudHeaderMode.Back,
				() => SetView(!_inventoryVisible),
				_inventoryVisible ? "Character" : "Inventory");
			_shell.SetTitle(_inventoryVisible ? "FLEET INVENTORY" : "Character Sheet");
		}
		SetView(_inventoryVisible);
		body.AddChild(content);
		body.Ready += () =>
			skills.CustomMinimumSize = new Vector2(inventory.GetCombinedMinimumSize().X, 0);
		return body;
	}

	private Control BuildIdentityRail(Pilot pilot, bool canCyclePilots, ShipInstance? assignedShip)
	{
		var rail = new VBoxContainer
		{
			CustomMinimumSize = new Vector2(IdentityRailWidth, 0),
			SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
		};
		rail.AddThemeConstantOverride("separation", 8);

		var portraitRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		portraitRow.AddThemeConstantOverride("separation", 6);
		portraitRow.AddChild(BuildPilotCursor(-1, canCyclePilots));
		var portrait = new UiFramedPortrait(
			new PilotPortrait(pilot.PortraitId))
		{
			SizeOverride = new UiSizeOverride(PortraitSize, PortraitSize),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
		};
		var randomizePalette = new TextureButton
		{
			Position = Vector2.Zero,
			Size = new Vector2(28, 28),
			TextureNormal = GD.Load<Texture2D>(PaletteIconPath)
				?? throw new InvalidOperationException($"Could not load palette icon '{PaletteIconPath}'."),
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			Modulate = HudPalettes.BlueCyan.Title,
			MouseDefaultCursorShape = CursorShape.PointingHand,
		};
		randomizePalette.Pressed += () =>
		{
			if (_pilotId is not null)
				PaletteRandomizeRequested?.Invoke(_pilotId);
		};
		portrait.AddChild(randomizePalette);
		portraitRow.AddChild(portrait);
		portraitRow.AddChild(BuildPilotCursor(1, canCyclePilots));
		rail.AddChild(portraitRow);
		rail.AddChild(BuildIdentityEditor(pilot));

		var identityIcons = IdentityRowPreview?.Invoke(pilot) ?? PilotIdentityIconRail.BuildFor(pilot);
		rail.AddChild(identityIcons);

		if (assignedShip is not null)
		{
			var spacer = new Control { CustomMinimumSize = new Vector2(0, 8) };
			rail.AddChild(spacer);
			rail.AddChild(BuildMeter(
				"SHIELD",
				assignedShip.TotalCurrentShieldPoints,
				assignedShip.TotalBaseShieldPoints,
				new Color(0.25f, 0.62f, 0.95f)));
			rail.AddChild(BuildMeter(
				"HULL",
				assignedShip.CurrentHullPoints,
				assignedShip.Loadout.BaseHullPoints,
				new Color(0.85f, 0.15f, 0.18f)));
		}

		var (currentXp, requiredXp) = PilotProgression.ProgressWithinLevel(pilot.ExperiencePoints);
		rail.AddChild(BuildMeter(
			"XP",
			requiredXp > 0 ? currentXp : 1,
			requiredXp > 0 ? requiredXp : 1,
			HudPalettes.PurpleRed.Secondary,
			requiredXp > 0 ? $"{currentXp} / {requiredXp}" : "MAX",
			rightCaption: $"LEVEL {pilot.ClaimedLevel}"));
		return rail;
	}

	private Control BuildIdentityEditor(Pilot pilot)
	{
		var display = new VBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
		};
		display.AddThemeConstantOverride("separation", 2);
		foreach (var text in new[] { pilot.TaggedName, $"\"{pilot.Nickname}\"" })
		{
			var label = new Label
			{
				Text = text,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				HorizontalAlignment = HorizontalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore,
			};
			HudStyles.ApplyTextRole(label, HudTextRole.Metadata);
			label.AddThemeColorOverride("font_color", HudPalettes.BlueCyan.Secondary);
			display.AddChild(label);
		}
		var editor = new InlineEditor(
			display,
			[
				HudWidgets.CreateIdentityField(pilot.Name, "First name", IdentityMaxLength, IdentityRailWidth),
				HudWidgets.CreateIdentityField(pilot.Nickname, "Nickname", IdentityMaxLength, IdentityRailWidth),
			],
			IdentityRailWidth,
			64);
		editor.Saved += values =>
		{
			var name = string.IsNullOrWhiteSpace(values[0]) ? pilot.Name : values[0].Trim();
			var nickname = string.IsNullOrWhiteSpace(values[1]) ? pilot.Nickname : values[1].Trim();
			if (name != pilot.Name || nickname != pilot.Nickname)
				IdentityEdited?.Invoke(pilot.Id, name, nickname);
		};
		return editor;
	}

	private Control BuildPilotCursor(int direction, bool visible)
	{
		var host = HudCycleArrow.Create(direction, PortraitSize, direction < 0 ? "Previous pilot" : "Next pilot", () =>
		{
			if (_pilotId is not null)
				PilotCycleRequested?.Invoke(_pilotId, direction);
		});
		host.Visible = visible;
		return host;
	}

	private static Control BuildMeter(
		string title,
		int current,
		int max,
		Color color,
		string? valueText = null,
		string? rightCaption = null)
	{
		max = Mathf.Max(1, max);
		current = Mathf.Clamp(current, 0, max);
		var meter = new VBoxContainer();
		meter.AddThemeConstantOverride("separation", 3);

		var caption = new Label
		{
			Text = $"{title}  {valueText ?? $"{current} / {max}"}",
			MouseFilter = MouseFilterEnum.Ignore,
		};
		HudStyles.ApplyTextRole(caption, HudTextRole.Metadata);
		caption.AddThemeColorOverride("font_color", HudPalettes.BlueCyan.Primary);
		if (rightCaption is null)
		{
			meter.AddChild(caption);
		}
		else
		{
			var heading = new HBoxContainer();
			caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			heading.AddChild(caption);
			var level = new Label { Text = rightCaption, MouseFilter = MouseFilterEnum.Ignore };
			HudStyles.ApplyTextRole(level, HudTextRole.Metadata);
			level.AddThemeColorOverride("font_color", HudPalettes.BlueCyan.Primary);
			heading.AddChild(level);
			meter.AddChild(heading);
		}

		var bar = new ProgressBar
		{
			CustomMinimumSize = new Vector2(0, 7),
			MaxValue = max,
			Value = current,
			ShowPercentage = false,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		bar.AddThemeStyleboxOverride("fill", BarStyle(color));
		bar.AddThemeStyleboxOverride(
			"background",
			BarStyle(HudPalettes.WithAlpha(HudPalettes.BlueCyan.Surface, 0.95f)));
		meter.AddChild(bar);
		return meter;
	}

	private static StyleBoxFlat BarStyle(Color color) =>
		new()
		{
			BgColor = color,
			CornerRadiusTopLeft = 2,
			CornerRadiusTopRight = 2,
			CornerRadiusBottomLeft = 2,
			CornerRadiusBottomRight = 2,
		};

	private Control BuildTree(Pilot pilot)
	{
		var body = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		body.AddThemeConstantOverride("separation", 8);

		var available = PilotSkillAvailability.AvailableToLearn(pilot).ToHashSet();
		var learned = pilot.LearnedSkills.ToHashSet();
		for (var tier = 1; tier < PilotProgression.MaxLevel; tier++)
			body.AddChild(BuildTierRow(pilot, tier, learned, available));

		return body;
	}

	private Control BuildTierRow(
		Pilot pilot,
		int tier,
		HashSet<EPilotSkillId> learned,
		HashSet<EPilotSkillId> available)
	{
		var row = new HBoxContainer
		{
			CustomMinimumSize = new Vector2(0, 68),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		row.AddThemeConstantOverride("separation", 10);

		var definitions = PilotSkillAvailability.TreeFor(pilot)
			.Where(definition => definition.Tier == tier)
			.ToArray();
		if (definitions.Length == 0)
		{
			row.AddChild(CreateTierLine(expand: true));
			return row;
		}

		row.AddChild(CreateTierLine(expand: false));
		foreach (var definition in definitions)
		{
			row.AddChild(BuildSkillNode(pilot, definition, learned, available));
			row.AddChild(CreateTierLine(expand: true));
		}

		return row;
	}

	private static ColorRect CreateTierLine(bool expand) =>
		new()
		{
			Color = HudPalettes.WithAlpha(HudPalettes.BlueCyan.Border, 0.7f),
			CustomMinimumSize = new Vector2(expand ? 0 : 28, 2),
			SizeFlagsHorizontal = expand ? SizeFlags.ExpandFill : SizeFlags.ShrinkBegin,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore,
		};

	private Control BuildSkillNode(
		Pilot pilot,
		PilotSkillDefinition definition,
		HashSet<EPilotSkillId> learned,
		HashSet<EPilotSkillId> available)
	{
		var isLearned = learned.Contains(definition.Id);
		var canLearn = available.Contains(definition.Id);
		var locked = !isLearned && !canLearn;
		var color = locked ? LockedColor : SkillColor(definition.Id);

		var host = new HudTooltipHost
		{
			CustomMinimumSize = new Vector2(SkillNodeSize, SkillNodeSize),
			MouseFilter = MouseFilterEnum.Stop,
		};
		host.SetTooltip(definition.SheetTooltip);

		var button = new Button
		{
			CustomMinimumSize = host.CustomMinimumSize,
			Size = host.CustomMinimumSize,
			Disabled = !canLearn,
			Icon = SvgIconLoader.LoadCentered(IconPathFor(definition.Id), color, SkillIconSize),
			ExpandIcon = false,
			IconAlignment = HorizontalAlignment.Center,
			VerticalIconAlignment = VerticalAlignment.Center,
			FocusMode = FocusModeEnum.None,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		button.AddThemeConstantOverride("h_separation", 0);
		button.AddThemeColorOverride("icon_disabled_color", Colors.White);
		ApplySkillBorder(button, isLearned, locked);

		if (canLearn)
		{
			host.MouseDefaultCursorShape = CursorShape.PointingHand;
			host.GuiInput += @event =>
			{
				if (@event is InputEventMouseButton
					{
						Pressed: true,
						ButtonIndex: MouseButton.Left,
					})
					SkillLearnRequested?.Invoke(pilot.Id, definition.Id);
			};
		}
		host.AddChild(button);
		return host;
	}

	private static void ApplySkillBorder(Button button, bool learned, bool locked)
	{
		var cyan = HudPalettes.BlueCyan.Secondary;
		var frame = new StyleBoxFlat
		{
			BgColor = new Color("#0b1726"),
			BorderColor = locked ? new Color("#606060") : cyan,
			ShadowColor = HudPalettes.WithAlpha(cyan, 0.32f),
			ShadowSize = learned ? 6 : 0,
		};
		frame.SetCornerRadiusAll(SkillNodeSize / 2);
		frame.SetBorderWidthAll(learned ? 4 : 1);
		foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
			button.AddThemeStyleboxOverride(state, frame);
	}

	private static Color SkillColor(EPilotSkillId id) => id switch
	{
		EPilotSkillId.ReinforcedHull => new Color("#ff748e"),
		EPilotSkillId.BetterRam => new Color("#7ee78d"),
		EPilotSkillId.HeatVents => new Color("#ff9a45"),
		EPilotSkillId.ShieldsUp => new Color("#5ebaff"),
		EPilotSkillId.OverchargeEngines => new Color("#ffdb56"),
		EPilotSkillId.DodgeThis => new Color("#4ce5cd"),
		EPilotSkillId.IonizedPayload => new Color("#b58aff"),
		EPilotSkillId.Brace => new Color("#f4c486"),
		EPilotSkillId.DefensiveManeuvers => new Color("#87a2ff"),
		EPilotSkillId.InTheFray => new Color("#ff6955"),
		EPilotSkillId.OneWithTheVoid => new Color("#de80ff"),
		EPilotSkillId.DronesYearnForMines => new Color("#c2dcef"),
		EPilotSkillId.HelpABotterOut => new Color("#4af8a6"),
		EPilotSkillId.IKnowABot => new Color("#ffb4ad"),
		EPilotSkillId.ReactiveShields => new Color("#65eaff"),
		EPilotSkillId.ShieldDynamo => new Color("#a4ffda"),
		EPilotSkillId.MarkWeakspot => new Color("#ff77d1"),
		EPilotSkillId.ThirstForScrap => new Color("#dcab72"),
		EPilotSkillId.YouLittleRat => new Color("#c4ef51"),
		EPilotSkillId.NothingButMetal => new Color("#a9bada"),
		EPilotSkillId.NotFullyFormed => new Color("#dfbfff"),
		_ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
	};

	private static string IconPathFor(EPilotSkillId skillId) =>
		skillId switch
		{
			EPilotSkillId.ShieldsUp => ShieldIconPath,
			EPilotSkillId.OverchargeEngines => OverchargeEnginesIconPath,
			EPilotSkillId.DodgeThis => DodgeIconPath,
			EPilotSkillId.IonizedPayload => LightningIconPath,
			EPilotSkillId.MarkWeakspot => CritIconPath,
			EPilotSkillId.ThirstForScrap => CritIconPath,
			EPilotSkillId.YouLittleRat => DodgeIconPath,
			EPilotSkillId.NothingButMetal => HullIconPath,
			EPilotSkillId.NotFullyFormed => SalvageIconPath,
			EPilotSkillId.ShieldDynamo => ShieldIconPath,
			EPilotSkillId.DefensiveManeuvers => ManeuverIconPath,
			EPilotSkillId.Brace => ShieldIconPath,
			EPilotSkillId.InTheFray => FrayIconPath,
			EPilotSkillId.OneWithTheVoid => VoidBombIconPath,
			EPilotSkillId.DronesYearnForMines => SalvageIconPath,
			EPilotSkillId.ReinforcedHull => HullIconPath,
			EPilotSkillId.BetterRam => BetterRamIconPath,
			EPilotSkillId.HeatVents => HeatIconPath,
			EPilotSkillId.ReactiveShields => ReactiveShieldsIconPath,
			EPilotSkillId.HelpABotterOut => HealIconPath,
			EPilotSkillId.IKnowABot => BotIconPath,
			_ => throw new ArgumentOutOfRangeException(nameof(skillId), skillId, null),
		};
}
