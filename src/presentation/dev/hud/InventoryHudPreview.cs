using Godot;
using System.Text.RegularExpressions;
using GrimSpace.Application;
using GrimSpace.Components;
using GrimSpace.Core.Log;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Ui.Components;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem.Presentation.Ui;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class InventoryHudPreview : Control
{
	internal const string IconRoot = "res://assets/ui/items/cores/";
	internal const int StashSize = 30;
	private const int ShipSlotCount = 4;
	private const float StashSlotSize = 80f;
	private static readonly EOperatorClassId[] PreviewClasses =
	[
		EOperatorClassId.SpaceRanger,
		EOperatorClassId.Support,
		EOperatorClassId.Tank,
		EOperatorClassId.Rogue,
	];
	private static readonly Vector2[] SharedShipSlotPositions =
	[
		new(0.25f, 0.25f),
		new(0.25f, 0.72f),
		new(0.55f, 0.5f),
		new(0.86f, 0.5f),
	];
	internal static readonly PreviewItem[] Examples =
	[
		new("Shield core", "shield_bubble.png", 2, new CoreSlot(ECoreKind.Shield),
			[new("Shield capacity", "+18%", "Shield"), new("Hull", "+23", "Hull")]),
		new("Generator core", "generator_orb.png", 2, new CoreSlot(ECoreKind.Generator),
			[new("Cooling", "+12%", "Heat"), new("Initiative", "+1")]),
		new("Lightning Cannon core", "lightning_cannon.png", 3, new CoreSlot(ECoreKind.Weapon, EAbilityKind.LightningCannon),
			[new("Ability damage", "+22%", "Damage"), new("Chains", "+1", "LightningCannon"), new("Ability heat", "-12%", "Heat")]),
		new("Void Bomb core", "void_bomb.png", 1, new CoreSlot(ECoreKind.Weapon, EAbilityKind.VoidBombLauncher),
			[new("Bomb fuel turns", "+1", "VoidBombLauncher")]),
		new("Ram core", "ram.png", 2, new CoreSlot(ECoreKind.Weapon, EAbilityKind.Ram),
			[new("Ram distance", "+1", "Range"), new("Ability damage", "+8%", "Damage")]),
		new("Goop Gun core", "goop_gun.png", 1, new CoreSlot(ECoreKind.Weapon, EAbilityKind.GoopGun),
			[new("Goop area", "+1", "GoopGun")]),
		new("Generator core", "generator_orb.png", 4, new CoreSlot(ECoreKind.Generator),
			[new("Cooling", "+20%", "Heat"), new("Shield capacity", "+15%", "Shield"),
				new("Hull", "+15%", "Hull"), new("Initiative", "+2")]),
	];
	private readonly PreviewItem?[] _items = new PreviewItem?[StashSize + PreviewClasses.Length * ShipSlotCount];
	private PreviewItem?[]? _initialStash;
	private readonly UiInventorySlot[] _slots = new UiInventorySlot[StashSize];
	private readonly TextureRect[] _shipFrames = new TextureRect[ShipSlotCount];
	private readonly TextureRect[] _shipIcons = new TextureRect[ShipSlotCount];
	private readonly HudTooltipHost[] _tooltips = new HudTooltipHost[StashSize + ShipSlotCount];
	private readonly List<PreviewItem> _scrapItems = [];
	private Pilot[] _pilots = null!;
	private ShipSlot[] _shipSlots = null!;
	private TextureRect _shipImage = null!;
	private int _selectedPilot;
	private AudioStream[] _installSounds = null!;
	private AudioStream[] _longInstallSounds = null!;
	private AudioStreamPlayer _installSoundPlayer = null!;
	private AudioStreamPlayer _scrapSoundPlayer = null!;
	private TextureRect _scrapIcon = null!;
	private HudTooltipHost _scrapTarget = null!;
	private CompactConfirmationPopup _scrapMenu = null!;
	private CompactConfirmationPopup _replacementMenu = null!;
	private PilotCharacterSheetOverlay _sheet = null!;
	private CompactConfirmationPopup _exitConfirmation = null!;
	private Input.MouseModeEnum? _mouseModeBeforeDrag;
	private int? _dragSource;

	internal event Action? Closed;
	internal bool ShowMerchantDivider { get; set; }

	internal void SetFooterCenterContent(Control content) => _sheet.SetFooterCenterContent(content);

	internal void SetInitialStash(IReadOnlyList<PreviewItem?> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		if (IsInsideTree() || items.Count != StashSize)
			throw new InvalidOperationException("Set a complete preview stash before adding the inventory to the scene.");
		_initialStash = items.ToArray();
	}

	internal PreviewItem?[] CaptureStash() => _items[..StashSize];

	internal void UpdateStash(IReadOnlyList<PreviewItem?> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		if (!IsNodeReady() || items.Count != StashSize)
			throw new InvalidOperationException("Update a complete stash after the inventory is ready.");
		for (var index = 0; index < StashSize; index++)
		{
			_items[index] = items[index];
			RefreshSlot(index);
		}
	}

	internal void SetViewVisible(bool visible)
	{
		if (!visible)
		{
			_scrapMenu.Hide();
			_replacementMenu.Hide();
			_exitConfirmation.Hide();
		}
		_sheet.Visible = visible;
		_sheet.ProcessMode = visible ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
	}

	public override void _Ready()
	{
		Array.Clear(_items);
		var stash = _initialStash ?? Examples;
		Array.Copy(stash, _items, stash.Length);
		_initialStash = null;
		var random = new Random(7);
		_pilots = PreviewClasses
			.Select((classId, index) => Pilot.CreateForShip($"inventory-preview-ship-{index}", classId, random))
			.ToArray();
		_installSounds =
		[
			GD.Load<AudioStream>("res://assets/sfx/ui/drill_click_01.wav")
				?? throw new InvalidOperationException("Could not load core installation SFX 01."),
			GD.Load<AudioStream>("res://assets/sfx/ui/drill_click_02.wav")
				?? throw new InvalidOperationException("Could not load core installation SFX 02."),
		];
		_longInstallSounds =
		[
			GD.Load<AudioStream>("res://assets/sfx/ui/drill_burst_03.wav")
				?? throw new InvalidOperationException("Could not load core installation burst SFX."),
			GD.Load<AudioStream>("res://assets/sfx/ui/drill_grind_01.wav")
				?? throw new InvalidOperationException("Could not load core installation grind SFX 01."),
			GD.Load<AudioStream>("res://assets/sfx/ui/drill_grind_02.wav")
				?? throw new InvalidOperationException("Could not load core installation grind SFX 02."),
		];
		_installSoundPlayer = new AudioStreamPlayer
		{
			Name = "CoreInstallSfx",
			Bus = AudioBuses.Sfx,
			VolumeDb = -6f,
		};
		AddChild(_installSoundPlayer);
		_scrapSoundPlayer = new AudioStreamPlayer
		{
			Name = "ScrapSfx",
			Bus = AudioBuses.Sfx,
			Stream = GD.Load<AudioStream>("res://assets/sfx/ui/739273__bboz87__machine-transformation-2.wav")
				?? throw new InvalidOperationException("Could not load scrap SFX."),
		};
		AddChild(_scrapSoundPlayer);
		var layout = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			SizeFlagsVertical = SizeFlags.ExpandFill,
		};
		layout.AddThemeConstantOverride("separation", 24);
		var ship = new Control
		{
			CustomMinimumSize = new Vector2(400, 400),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
		};
		layout.AddChild(ship);
		_shipImage = new TextureRect
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		ship.AddChild(_shipImage);
		for (var index = 0; index < ShipSlotCount; index++)
			AddShipSlot(ship, StashSize + index);
		AddScrapTarget(ship);

		layout.AddChild(HudWidgets.CreateCenteredDivider(
			440f, HudPalettes.WithAlpha(HudPalettes.BlueCyan.Secondary, 0.55f)));
		var inventory = new Control
		{
			CustomMinimumSize = new Vector2(484f, 0f),
			SizeFlagsVertical = SizeFlags.ExpandFill,
		};
		layout.AddChild(inventory);
		if (ShowMerchantDivider)
		{
			var dividerSpace = new Control
			{
				CustomMinimumSize = new Vector2(2f, 0f),
				SizeFlagsVertical = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore,
			};
			var divider = HudWidgets.CreateCenteredDivider(440f, HudPalettes.PurpleRed.Highlight);
			divider.AnchorBottom = 1f;
			divider.OffsetLeft = -12f;
			divider.OffsetRight = -10f;
			dividerSpace.AddChild(divider);
			layout.AddChild(dividerSpace);
		}
		var scroll = new ScrollContainer
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			OffsetRight = -56f,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		ModalShell.ApplyScrollBarPalette(scroll, HudPalettes.BlueCyan);
		inventory.AddChild(scroll);
		var gridMargin = new MarginContainer();
		gridMargin.AddThemeConstantOverride("margin_left", 8);
		gridMargin.AddThemeConstantOverride("margin_right", 8);
		gridMargin.AddThemeConstantOverride("margin_top", 8);
		gridMargin.AddThemeConstantOverride("margin_bottom", 8);
		scroll.AddChild(gridMargin);
		var grid = new GridContainer { Columns = 5 };
		grid.AddThemeConstantOverride("h_separation", 0);
		grid.AddThemeConstantOverride("v_separation", 0);
		gridMargin.AddChild(grid);
		for (var index = 0; index < StashSize; index++)
		{
			grid.AddChild(CreateSlot(index, StashSlotSize));
		}
		var sort = new Button
		{
			Name = "SortButton",
			ThemeTypeVariation = "MapIconButton",
			MouseDefaultCursorShape = CursorShape.PointingHand,
			AnchorLeft = 1f,
			AnchorRight = 1f,
			OffsetLeft = -48f,
			OffsetRight = 0f,
			OffsetBottom = 48f,
		};
		sort.AddChild(new TextureRect
		{
			Texture = GD.Load<Texture2D>("res://assets/ui/items/sort.png")
				?? throw new InvalidOperationException("Could not load sort icon."),
			AnchorLeft = 0.18f,
			AnchorTop = 0.18f,
			AnchorRight = 0.82f,
			AnchorBottom = 0.82f,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Modulate = HudPalettes.BlueCyan.Secondary,
			MouseFilter = MouseFilterEnum.Ignore,
		});
		var sortTooltip = new HudTooltipHost
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			MouseFilter = MouseFilterEnum.Pass,
		};
		sortTooltip.SetTooltip("Sort");
		sort.AddChild(sortTooltip);
		sort.Pressed += SortStash;
		inventory.AddChild(sort);
		_sheet = new PilotCharacterSheetOverlay { Name = "PilotSheet" };
		_sheet.SetInventoryView(layout, initiallyVisible: true);
		_sheet.SetCloseRequestHandler(RequestClose);
		_sheet.Closed += () => Closed?.Invoke();
		_sheet.PilotCycleRequested += (_, direction) =>
			SelectPilot((_selectedPilot + direction + _pilots.Length) % _pilots.Length);
		_sheet.SkillLearnRequested += (_, skill) =>
		{
			_pilots[_selectedPilot] = _pilots[_selectedPilot].LearnPilotSkill(skill);
			OpenPilotSheet();
		};
		_sheet.IdentityEdited += (_, name, nickname) =>
		{
			_pilots[_selectedPilot] = _pilots[_selectedPilot].WithIdentity(name, nickname);
			OpenPilotSheet();
		};
		_sheet.PaletteRandomizeRequested += _ =>
		{
			var pilot = _pilots[_selectedPilot];
			var portrait = PilotPortraitId.WithRandomOtherPalette(pilot.PortraitId, Random.Shared);
			_pilots[_selectedPilot] = pilot.WithIdentity(pilot.Name, pilot.Nickname, portrait);
			OpenPilotSheet();
		};
		AddChild(_sheet);
		_scrapMenu = new CompactConfirmationPopup { Name = "ScrapMenu" };
		AddChild(_scrapMenu);
		_replacementMenu = new CompactConfirmationPopup { Name = "CoreReplacementConfirmation" };
		AddChild(_replacementMenu);
		_exitConfirmation = new CompactConfirmationPopup { Name = "ScrapExitConfirmation" };
		AddChild(_exitConfirmation);
		RefreshScrapTarget();
		SelectPilot(0);
	}

	private void SelectPilot(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _pilots.Length);
		_replacementMenu.Hide();
		_selectedPilot = index;
		var chassis = ShipCatalog.BaselineChassisFor(_pilots[index].ClassId);
		var imagePath = chassis switch
		{
			EType.Fighter => "res://assets/ui/ship_wireframes/fighter.png",
			EType.RepurposedMiner => "res://assets/ui/ship_wireframes/repurposed_miner.png",
			EType.IndustrialGooper => "res://assets/ui/ship_wireframes/industrial_gooper.png",
			EType.Rogue => "res://assets/ui/ship_wireframes/rogue.png",
			_ => throw new InvalidOperationException($"No preview wireframe for '{chassis}'."),
		};
		_shipImage.Texture = GD.Load<Texture2D>(imagePath)
			?? throw new InvalidOperationException($"Could not load ship wireframe '{imagePath}'.");
		var abilities = ShipCatalog.NewRunLoadoutFor(chassis).InstalledAbilities
			.Select(ability => ability.Kind)
			.Distinct()
			.ToArray();
		if (abilities.Length != ShipSlotCount - 2)
			throw new InvalidOperationException($"Preview '{chassis}' needs two distinct ability slots.");
		_shipSlots =
		[
			.. abilities.Select(ability => new ShipSlot(
				$"{Regex.Replace(ability.ToString(), "(?<=[a-z])(?=[A-Z])", " ")} slot",
				"res://assets/ui/items/core_frame.png",
				new CoreSlot(ECoreKind.Weapon, ability))),
			new("Shield slot", IconRoot + "shield_bubble.png", new CoreSlot(ECoreKind.Shield)),
			new("Generator slot", IconRoot + "generator_orb.png", new CoreSlot(ECoreKind.Generator)),
		];
		for (var slot = 0; slot < StashSize + ShipSlotCount; slot++)
			RefreshSlot(slot);
		OpenPilotSheet();
	}

	private void OpenPilotSheet() =>
		_sheet.Open(_pilots[_selectedPilot], canCyclePilots: true, canDismiss: false);

	private int ItemIndex(int slot) =>
		slot < StashSize ? slot : slot + _selectedPilot * ShipSlotCount;

	public override void _Notification(int what)
	{
		if (what == NotificationDragEnd)
		{
			if (_dragSource is { } source)
			{
				_dragSource = null;
				RefreshSlot(source);
			}
			SetInvalidSlots(null);
			RestoreMouseMode();
		}
	}

	public override void _ExitTree() => RestoreMouseMode();

	private void AddShipSlot(Control ship, int index)
	{
		const float halfSize = 40f;
		const float dropMargin = 16f;
		var shipIndex = index - StashSize;
		var center = SharedShipSlotPositions[shipIndex];
		var slot = new HudTooltipHost
		{
			Name = $"ShipSlot{shipIndex}",
			AnchorLeft = center.X,
			AnchorTop = center.Y,
			AnchorRight = center.X,
			AnchorBottom = center.Y,
			OffsetLeft = -halfSize - dropMargin,
			OffsetTop = -halfSize - dropMargin,
			OffsetRight = halfSize + dropMargin,
			OffsetBottom = halfSize + dropMargin,
			MouseFilter = MouseFilterEnum.Stop,
			MouseDefaultCursorShape = CursorShape.PointingHand,
		};
		slot.AddChild(DropTargetBackground(Vector2.One * dropMargin, halfSize * 2f));
		var frame = ShipBox.Frame(Vector2.One * dropMargin, halfSize * 2f, HudPalettes.BlueCyan.Primary);
		slot.AddChild(frame);
		_shipFrames[shipIndex] = frame;
		var icon = new TextureRect
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			OffsetLeft = dropMargin + halfSize * 2f * 0.18f,
			OffsetTop = dropMargin + halfSize * 2f * 0.18f,
			OffsetRight = -dropMargin - halfSize * 2f * 0.18f,
			OffsetBottom = -dropMargin - halfSize * 2f * 0.18f,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		slot.AddChild(icon);
		_shipIcons[shipIndex] = icon;
		_tooltips[index] = slot;
		ConfigureDrag(slot, index, slot);
		slot.GuiInput += input => HandleRightClick(index, slot, input);
		ship.AddChild(slot);
	}

	private UiInventorySlot CreateSlot(int index, float size)
	{
		var slot = new UiInventorySlot
		{
			Name = $"StashSlot{index}",
			SizeOverride = new UiSizeOverride(Width: size, Height: size),
		};
		var tooltip = new HudTooltipHost
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			MouseFilter = MouseFilterEnum.Pass,
		};
		ConfigureDrag(tooltip, index, tooltip);
		ConfigureDrag(slot, index, tooltip);
		tooltip.GuiInput += input => HandleRightClick(index, tooltip, input);
		slot.AddChild(tooltip);
		_slots[index] = slot;
		_tooltips[index] = tooltip;
		return slot;
	}

	private void ConfigureDrag(Control control, int index, Control source) =>
		control.SetDragForwarding(
			Callable.From<Vector2, Variant>(_ => BeginDrag(index, source)),
			Callable.From<Vector2, Variant, bool>((_, data) => CanDrop(index, data)),
			Callable.From<Vector2, Variant>((_, data) => Drop(index, data)));

	private void AddScrapTarget(Control ship)
	{
		_scrapTarget = new HudTooltipHost
		{
			Name = "ScrapTarget",
			AnchorLeft = 1f,
			AnchorRight = 1f,
			OffsetLeft = -80f,
			OffsetTop = 0f,
			OffsetRight = 0f,
			OffsetBottom = 80f,
			MouseFilter = MouseFilterEnum.Stop,
		};
		_scrapTarget.SetTooltip("Scrap can");
		_scrapTarget.AddChild(DropTargetBackground(Vector2.One * 8f, 64f));
		_scrapTarget.AddChild(ShipBox.Frame(Vector2.One * 8f, 64f, HudPalettes.PurpleRed.Secondary));
		_scrapIcon = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			Texture = GD.Load<Texture2D>("res://assets/ui/items/scrap.png")
				?? throw new InvalidOperationException("Could not load scrap icon."),
			Position = Vector2.One * 20f,
			Size = Vector2.One * 40f,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Modulate = HudPalettes.PurpleRed.Secondary,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		_scrapTarget.AddChild(_scrapIcon);
		_scrapTarget.SetDragForwarding(
			default,
			Callable.From<Vector2, Variant, bool>((_, data) => CanQueueScrap(data)),
			Callable.From<Vector2, Variant>((_, data) => QueueScrap(data)));
		_scrapTarget.GuiInput += input =>
		{
			if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
				return;
			_scrapTarget.AcceptEvent();
			if (_scrapItems.Count == 0)
			{
				GameLog.Log("[inventory preview] Scrap can is empty.");
				return;
			}
			var noun = _scrapItems.Count == 1 ? "item" : "items";
			_scrapMenu.Request(_scrapTarget, () =>
			{
				ScrapQueuedItems();
			}, $"Scrap {_scrapItems.Count} {noun} for ? alloy", RestoreQueuedItems);
		};
		ship.AddChild(_scrapTarget);
	}

	private static Polygon2D DropTargetBackground(Vector2 position, float size) =>
		new()
		{
			Position = position,
			Color = HudPalettes.BlueCyan.DeepSurface,
			Polygon =
			[
				new Vector2(0.1f, 0.04f) * size,
				new Vector2(0.9f, 0.04f) * size,
				new Vector2(0.96f, 0.1f) * size,
				new Vector2(0.96f, 0.9f) * size,
				new Vector2(0.9f, 0.96f) * size,
				new Vector2(0.1f, 0.96f) * size,
				new Vector2(0.04f, 0.9f) * size,
				new Vector2(0.04f, 0.1f) * size,
			],
		};

	private bool RequestClose() => RequestCloseFrom(_sheet.CloseAnchor, _sheet.Close);

	internal bool RequestCloseFrom(Control anchor, Action close)
	{
		_replacementMenu.Hide();
		if (_exitConfirmation.Visible)
			return false;
		if (_scrapItems.Count == 0)
			return true;
		_scrapMenu.Hide();
		var noun = _scrapItems.Count == 1 ? "item" : "items";
		_exitConfirmation.Request(anchor, () =>
		{
			ScrapQueuedItems();
			close();
		}, $"Scrap {_scrapItems.Count} {noun}?");
		return false;
	}

	private bool CanQueueScrap(Variant data) =>
		data.VariantType == Variant.Type.Int
		&& data.AsInt64() >= 0
		&& data.AsInt64() < StashSize
		&& _items[ItemIndex((int)data.AsInt64())] is not null;

	private void QueueScrap(Variant data)
	{
		if (!CanQueueScrap(data))
			return;
		var source = (int)data.AsInt64();
		_scrapItems.Add(_items[ItemIndex(source)]!);
		_items[ItemIndex(source)] = null;
		RefreshSlot(source);
		RefreshScrapTarget();
	}

	private void ScrapQueuedItems()
	{
		_scrapItems.Clear();
		RefreshScrapTarget();
		_scrapSoundPlayer.Play();
	}

	private bool RestoreQueuedItems()
	{
		if (_items.Take(StashSize).Count(item => item is null) < _scrapItems.Count)
		{
			GameLog.Log("[inventory preview] Not enough stash space to restore all queued items.");
			return false;
		}
		foreach (var item in _scrapItems)
		{
			var target = Array.FindIndex(_items, 0, StashSize, candidate => candidate is null);
			_items[target] = item;
			RefreshSlot(target);
		}
		_scrapItems.Clear();
		RefreshScrapTarget();
		return true;
	}

	private void RefreshScrapTarget()
	{
		_scrapIcon.Modulate = _scrapItems.Count > 0
			? HudPalettes.PurpleRed.Highlight
			: HudPalettes.PurpleRed.Secondary;
	}

	private void SortStash()
	{
		var sorted = _items.Take(StashSize).OfType<PreviewItem>()
			.OrderBy(item => item.CoreSlot.Kind)
			.ThenByDescending(item => item.Tier)
			.ThenBy(item => item.Name, StringComparer.Ordinal)
			.ToArray();
		Array.Clear(_items, 0, StashSize);
		Array.Copy(sorted, _items, sorted.Length);
		for (var index = 0; index < StashSize; index++)
			RefreshSlot(index);
	}

	private Variant BeginDrag(int index, Control source)
	{
		if (index >= StashSize || _items[ItemIndex(index)] is not { } item)
			return default;
		var preview = new Control { MouseFilter = MouseFilterEnum.Ignore };
		var previewSlot = new UiInventorySlot
		{
			SizeOverride = new UiSizeOverride(Width: 80f, Height: 80f),
			Size = new Vector2(80f, 80f),
			Position = new Vector2(-40f, -40f),
			MouseFilter = MouseFilterEnum.Ignore,
		};
		previewSlot.SetIcon(LoadIcon(IconRoot + item.Icon), TierColor(item.Tier));
		preview.AddChild(previewSlot);
		source.SetDragPreview(preview);
		_dragSource = index;
		_slots[index].SetIcon(null);
		_mouseModeBeforeDrag = Input.MouseMode;
		Input.MouseMode = Input.MouseModeEnum.Hidden;
		SetInvalidSlots(index);
		return index;
	}

	private void RestoreMouseMode()
	{
		if (_mouseModeBeforeDrag is not { } mode)
			return;
		Input.MouseMode = mode;
		_mouseModeBeforeDrag = null;
	}

	private void SetInvalidSlots(int? source)
	{
		var normal = HudPalettes.BlueCyan;
		var red = HudPalettes.PurpleRed.Highlight;
		var invalidPalette = normal with { Secondary = red, Highlight = red };
		for (var index = 0; index < StashSize + ShipSlotCount; index++)
		{
			var invalid = source is { } dragSource && index != dragSource && !CanDrop(index, dragSource);
			if (index < StashSize)
				_slots[index].SetPalette(invalid ? invalidPalette : normal);
			else
				RefreshShipFrame(index, invalid);
		}
	}

	private void RefreshShipFrame(int index, bool invalid)
	{
		var color = invalid
			? HudPalettes.PurpleRed.Highlight
			: _items[ItemIndex(index)] is not null ? HudPalettes.Gold.Secondary : HudPalettes.BlueCyan.Primary;
		((ShaderMaterial)_shipFrames[index - StashSize].Material).SetShaderParameter("edge_color", color);
	}

	private void HandleRightClick(int source, Control control, InputEvent input)
	{
		if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }
			|| _items[ItemIndex(source)] is not { } item)
			return;
		control.AcceptEvent();
		if (source >= StashSize)
		{
			GameLog.Log("[inventory preview] Installed cores cannot be removed.");
			return;
		}
		var target = -1;
		for (var index = StashSize; index < StashSize + ShipSlotCount; index++)
		{
			if (Fits(index, item) && (target < 0 || _items[ItemIndex(index)] is null))
			{
				target = index;
				if (_items[ItemIndex(index)] is null)
					break;
			}
		}
		if (target < 0)
			GameLog.Log("[inventory preview] No matching ship slot.");
		if (target >= 0)
			Drop(target, source);
	}

	private bool CanDrop(int target, Variant data)
	{
		if (data.VariantType != Variant.Type.Int)
			return false;
		var source = data.AsInt64();
		if (source < 0 || source >= StashSize || source == target
			|| _items[ItemIndex((int)source)] is not { } item)
			return false;
		return Fits(target, item);
	}

	private bool Fits(int index, PreviewItem item) =>
		index < StashSize || _shipSlots[index - StashSize].CoreSlot == item.CoreSlot;

	private void Drop(int target, Variant data)
	{
		if (!CanDrop(target, data))
			return;
		var source = (int)data.AsInt64();
		var sourceItem = ItemIndex(source);
		var targetItem = ItemIndex(target);
		if (target >= StashSize && _items[targetItem] is { } oldCore)
		{
			var newCore = _items[sourceItem]!;
			var pilot = _selectedPilot;
			_replacementMenu.Request(_tooltips[target], () =>
			{
				if (_selectedPilot != pilot || !_tooltips[target].IsVisibleInTree()
					|| !ReferenceEquals(_items[sourceItem], newCore)
					|| !ReferenceEquals(_items[targetItem], oldCore))
				{
					GameLog.Log("[inventory preview] Replacement cancelled: inventory changed.");
					return;
				}
				_items[sourceItem] = null;
				_items[targetItem] = newCore;
				RefreshSlot(source);
				RefreshSlot(target);
				PlayInstallSound();
			}, "Older core will be destroyed");
			return;
		}
		(_items[sourceItem], _items[targetItem]) = (_items[targetItem], _items[sourceItem]);
		RefreshSlot(source);
		RefreshSlot(target);
		if (target >= StashSize)
			PlayInstallSound();
	}

	private void PlayInstallSound()
	{
		var sounds = Random.Shared.Next(4) == 0 ? _longInstallSounds : _installSounds;
		_installSoundPlayer.Stream = sounds[Random.Shared.Next(sounds.Length)];
		_installSoundPlayer.Play();
	}

	private void RefreshSlot(int index)
	{
		var item = _items[ItemIndex(index)];
		if (index >= StashSize)
		{
			var invalid = _dragSource is { } source && index != source && !CanDrop(index, source);
			RefreshShipFrame(index, invalid);
		}
		if (item is not null)
		{
			SetSlotIcon(index, LoadIcon(IconRoot + item.Icon), TierColor(item.Tier));
			_tooltips[index].SetTooltip(new HudTooltipContent(item.Name, "") { Rows = item.Modifiers });
		}
		else if (index >= StashSize)
		{
			var shipSlot = _shipSlots[index - StashSize];
			SetSlotIcon(index, LoadIcon(shipSlot.EmptyIconPath), new Color(0.6f, 0.85f, 1f, 0.3f));
			_tooltips[index].SetTooltip(new HudTooltipContent(shipSlot.Name, "Empty"));
		}
		else
		{
			_slots[index].SetIcon(null);
			_tooltips[index].SetTooltip("");
		}
	}

	private void SetSlotIcon(int index, Texture2D texture, Color color)
	{
		if (index < StashSize)
		{
			_slots[index].SetIcon(texture, color);
			return;
		}
		var icon = _shipIcons[index - StashSize];
		icon.Texture = texture;
		icon.Modulate = color;
	}

	private static Texture2D LoadIcon(string path)
	{
		return GD.Load<Texture2D>(path)
			?? throw new InvalidOperationException($"Could not load preview core icon '{path}'.");
	}

	internal static Color TierColor(int tier) =>
		tier switch
		{
			1 => new Color(0.42f, 1f, 0.52f),
			2 => new Color(0.38f, 0.62f, 1f),
			3 => new Color(0.72f, 0.42f, 1f),
			4 => new Color(1f, 0.82f, 0.28f),
			_ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown preview core tier."),
		};

	internal sealed record PreviewItem(
		string Name,
		string Icon,
		int Tier,
		CoreSlot CoreSlot,
		IReadOnlyList<HudTooltipRow> Modifiers);

	private sealed record ShipSlot(string Name, string EmptyIconPath, CoreSlot CoreSlot);
}
