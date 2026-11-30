using Godot;
using GrimSpace.Application;
using System.Text.RegularExpressions;
using GrimSpace.Components;
using GrimSpace.Core.Log;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Ui.Components;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using DisplayItem = GrimSpace.World.StarSystem.Presentation.Ui.CoreItemDisplay.Item;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

public sealed partial class FleetInventoryHudOverlay : Control
{
    internal const string IconRoot = CoreItemDisplay.IconRoot;
    internal const int MinimumStashSlots = 30;
    private const int ShipSlotCount = 4;
    private const float StashSlotSize = 80f;
    private const float ShipPanelSize = 400f;
    private const float SortButtonSize = 48f;
    private const float ScrapTargetSize = 80f;
    private static readonly Vector2[] SharedShipSlotPositions =
    [
        new(0.25f, 0.25f),
        new(0.25f, 0.72f),
        new(0.55f, 0.5f),
        new(0.86f, 0.5f),
    ];
    private DisplayItem?[] _items = new DisplayItem?[MinimumStashSlots];
    private readonly DisplayItem?[] _equipment = new DisplayItem?[ShipSlotCount];
    private readonly List<string?> _stashOrder = Enumerable.Repeat<string?>(null, MinimumStashSlots).ToList();
    private readonly List<UiInventorySlot> _slots = [];
    private readonly TextureRect[] _shipFrames = new TextureRect[ShipSlotCount];
    private readonly TextureRect[] _shipIcons = new TextureRect[ShipSlotCount];
    private readonly Dictionary<int, HudTooltipHost> _tooltips = [];
    private readonly List<DisplayItem> _scrapItems = [];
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
    private GridContainer _grid = null!;
    private Label _feedback = null!;
    private State _run = null!;
    private ShipInstance? _ship;

    public event Action? Closed;
    public event Func<string, string, CoreSlot, string?, bool>? InstallRequested;
    public event Func<IReadOnlyList<string>, bool>? ScrapRequested;
    public event Action<string, EPilotSkillId>? SkillLearnRequested;
    public event Action<string>? DismissRequested;
    public event Action<string, string, string>? IdentityEdited;
    public event Action<string>? PaletteRandomizeRequested;
    internal bool ShowMerchantDivider { get; set; }
    public bool IsOpen => IsNodeReady() && _sheet.IsOpen && _sheet.IsVisibleInTree();
    public bool TryHandleInput(InputEvent input) => IsOpen && _sheet.TryHandleInput(input);
    public void Close() => _sheet.Close();

    internal void SetFooterCenterContent(Control content) => _sheet.SetFooterCenterContent(content);

    public void Open(State run, string pilotId, bool? showInventory = null)
    {
        _run = run;
        _feedback.Text = "";
        _pilots = run.PilotRegistry.All.ToArray();
        _selectedPilot = Array.FindIndex(_pilots, pilot => pilot.Id == pilotId);
        if (_selectedPilot < 0)
            throw new InvalidOperationException($"Pilot '{pilotId}' is not in this run.");
        SetViewVisible(true);
        Sync(run);
        if (showInventory is not null)
            _sheet.Open(_pilots[_selectedPilot], _pilots.Length > 1, _ship,
                canDismiss: _pilots.Length > 1, showInventory: showInventory);
    }

    public void Sync(State run)
    {
        if (!IsNodeReady())
            throw new InvalidOperationException("Inventory must be ready before synchronization.");
        _run = run;
        var selectedId = _pilots.Length > 0 ? _pilots[_selectedPilot].Id : null;
        _pilots = run.PilotRegistry.All.ToArray();
        if (_pilots.Length == 0)
        {
            Close();
            return;
        }
        _selectedPilot = System.Math.Max(0, Array.FindIndex(_pilots, pilot => pilot.Id == selectedId));
        var stash = run.ItemInventory.StashCoresOwnedBy(State.PlayerFleetUnitId).ToDictionary(core => core.Id);
        _scrapItems.RemoveAll(item => !stash.ContainsKey(item.Core.Id));
        var queued = _scrapItems.Select(item => item.Core.Id).ToHashSet(StringComparer.Ordinal);
        for (var index = 0; index < _stashOrder.Count; index++)
            if (_stashOrder[index] is { } id && (!stash.ContainsKey(id) || queued.Contains(id)))
                _stashOrder[index] = null;
        foreach (var core in stash.Values.Where(core => !queued.Contains(core.Id) && !_stashOrder.Contains(core.Id)))
        {
            var empty = _stashOrder.FindIndex(id => id is null);
            if (empty < 0)
                _stashOrder.Add(core.Id);
            else
                _stashOrder[empty] = core.Id;
        }
        _items = _stashOrder.Select(id => id is null ? null : CoreItemDisplay.Create(stash[id])).ToArray();
        while (_slots.Count < _items.Length)
            _grid.AddChild(CreateSlot(_slots.Count, StashSlotSize));
        RefreshScrapTarget();
        SelectPilot(_selectedPilot);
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
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _pilots = [];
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
        var shipColumn = new Control
        {
            CustomMinimumSize = new Vector2(ShipPanelSize, ShipPanelSize),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        layout.AddChild(shipColumn);
        var ship = new Control
        {
            AnchorRight = 1f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetTop = -ShipPanelSize / 2f,
            OffsetBottom = ShipPanelSize / 2f,
        };
        shipColumn.AddChild(ship);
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
            AddShipSlot(ship, -index - 1);
        AddScrapTarget(shipColumn);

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
            OffsetBottom = -48f,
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
        _grid = grid;
        grid.AddThemeConstantOverride("h_separation", 0);
        grid.AddThemeConstantOverride("v_separation", 0);
        gridMargin.AddChild(grid);
        for (var index = 0; index < MinimumStashSlots; index++)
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
            OffsetLeft = -SortButtonSize,
            OffsetRight = 0f,
            OffsetTop = (ScrapTargetSize - SortButtonSize) / 2f,
            OffsetBottom = (ScrapTargetSize + SortButtonSize) / 2f,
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
        _feedback = new Label { MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _feedback.AnchorTop = 1f;
        _feedback.AnchorBottom = 1f;
        _feedback.OffsetTop = -48f;
        _feedback.OffsetBottom = 0f;
        _feedback.AnchorRight = 1f;
        inventory.AddChild(_feedback);
        _sheet = new PilotCharacterSheetOverlay { Name = "PilotSheet" };
        _sheet.SetInventoryView(layout);
        _sheet.SetCloseRequestHandler(RequestClose);
        _sheet.Closed += () => Closed?.Invoke();
        _sheet.PilotCycleRequested += (_, direction) =>
            SelectPilot((_selectedPilot + direction + _pilots.Length) % _pilots.Length);
        _sheet.SkillLearnRequested += (id, skill) => SkillLearnRequested?.Invoke(id, skill);
        _sheet.IdentityEdited += (id, name, nickname) => IdentityEdited?.Invoke(id, name, nickname);
        _sheet.PaletteRandomizeRequested += id => PaletteRandomizeRequested?.Invoke(id);
        _sheet.DismissRequested += id => DismissRequested?.Invoke(id);
        AddChild(_sheet);
        _scrapMenu = new CompactConfirmationPopup { Name = "ScrapMenu" };
        AddChild(_scrapMenu);
        _replacementMenu = new CompactConfirmationPopup { Name = "CoreReplacementConfirmation" };
        AddChild(_replacementMenu);
        _exitConfirmation = new CompactConfirmationPopup { Name = "ScrapExitConfirmation" };
        AddChild(_exitConfirmation);
        RefreshScrapTarget();
    }

    private void SelectPilot(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _pilots.Length);
        _replacementMenu.Hide();
        _selectedPilot = index;
        _ship = _pilots[index].AssignedShipId is { } shipId && _run.ItemInventory.TryGet(shipId, out var assigned)
            ? assigned : null;
        var chassis = _ship?.Spec.Chassis ?? ShipCatalog.BaselineChassisFor(_pilots[index].ClassId);
        var imagePath = chassis switch
        {
            EType.Fighter => "res://assets/ui/ship_wireframes/fighter.png",
            EType.RepurposedMiner => "res://assets/ui/ship_wireframes/repurposed_miner.png",
            EType.IndustrialGooper => "res://assets/ui/ship_wireframes/industrial_gooper.png",
            EType.Rogue => "res://assets/ui/ship_wireframes/rogue.png",
            _ => throw new InvalidOperationException($"No inventory wireframe for '{chassis}'."),
        };
        _shipImage.Texture = GD.Load<Texture2D>(imagePath)
            ?? throw new InvalidOperationException($"Could not load ship wireframe '{imagePath}'.");
        var abilities = (_ship?.Spec ?? ShipCatalog.SpecFor(chassis)).Slots
            .Select(slot => slot.Mount.Kind)
            .Distinct()
            .ToArray();
        if (abilities.Length != ShipSlotCount - 2)
            throw new InvalidOperationException($"Inventory '{chassis}' needs two distinct ability slots.");
        _shipSlots =
        [
            .. abilities.Select(ability => new ShipSlot(
                $"{Regex.Replace(ability.ToString(), "(?<=[a-z])(?=[A-Z])", " ")} slot",
                "res://assets/ui/items/core_frame.png",
                new CoreSlot(ECoreKind.Weapon, ability))),
            new("Shield slot", IconRoot + "shield_bubble.png", new CoreSlot(ECoreKind.Shield)),
            new("Generator slot", IconRoot + "generator_orb.png", new CoreSlot(ECoreKind.Generator)),
        ];
        for (var equipment = 0; equipment < ShipSlotCount; equipment++)
            _equipment[equipment] = _ship is not null
                && _ship.MountedCores.TryGetValue(_shipSlots[equipment].CoreSlot, out var mounted)
                    ? CoreItemDisplay.Create(mounted) : null;
        foreach (var slot in SlotIndices())
            RefreshSlot(slot);
        OpenPilotSheet();
    }

    private void OpenPilotSheet() =>
        _sheet.Open(_pilots[_selectedPilot], _pilots.Length > 1, _ship, canDismiss: _pilots.Length > 1);

    private DisplayItem? ItemAt(int slot) => slot >= 0 ? _items[slot] : _equipment[-slot - 1];
    private IEnumerable<int> SlotIndices() =>
        Enumerable.Range(0, _items.Length).Concat(Enumerable.Range(1, ShipSlotCount).Select(index => -index));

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
        var shipIndex = -index - 1;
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
        _slots.Add(slot);
        _tooltips[index] = tooltip;
        return slot;
    }

    private void ConfigureDrag(Control control, int index, Control source) =>
        control.SetDragForwarding(
            Callable.From<Vector2, Variant>(_ => BeginDrag(index, source)),
            Callable.From<Vector2, Variant, bool>((_, data) => CanDrop(index, data)),
            Callable.From<Vector2, Variant>((_, data) => Drop(index, data)));

    private void AddScrapTarget(Control shipColumn)
    {
        _scrapTarget = new HudTooltipHost
        {
            Name = "ScrapTarget",
            AnchorLeft = 1f,
            AnchorRight = 1f,
            OffsetLeft = -ScrapTargetSize,
            OffsetTop = 0f,
            OffsetRight = 0f,
            OffsetBottom = ScrapTargetSize,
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
                Report("Scrap can is empty.");
                return;
            }
            var noun = _scrapItems.Count == 1 ? "item" : "items";
            var alloy = _scrapItems.Sum(item => Inventory.ScrapAlloyFor(item.Core));
            _scrapMenu.Request(_scrapTarget, () => ScrapQueuedItems(),
                $"Scrap {_scrapItems.Count} {noun} for {alloy} alloy", RestoreQueuedItems);
        };
        shipColumn.AddChild(_scrapTarget);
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
            if (ScrapQueuedItems())
                close();
        }, $"Scrap {_scrapItems.Count} {noun} for {_scrapItems.Sum(item => Inventory.ScrapAlloyFor(item.Core))} alloy?");
        return false;
    }

    private bool CanQueueScrap(Variant data) =>
        data.VariantType == Variant.Type.Int
        && data.AsInt64() >= 0
        && data.AsInt64() < _items.Length
        && _items[(int)data.AsInt64()] is not null;

    private void QueueScrap(Variant data)
    {
        if (!CanQueueScrap(data))
            return;
        var source = (int)data.AsInt64();
        _scrapItems.Add(_items[source]!);
        _items[source] = null;
        _stashOrder[source] = null;
        RefreshSlot(source);
        RefreshScrapTarget();
    }

    private bool ScrapQueuedItems()
    {
        var request = ScrapRequested ?? throw new InvalidOperationException("Inventory has no scrap intent handler.");
        if (!request(_scrapItems.Select(item => item.Core.Id).ToArray()))
            return false;
        _scrapItems.Clear();
        Sync(_run);
        RefreshScrapTarget();
        _scrapSoundPlayer.Play();
        return true;
    }

    private bool RestoreQueuedItems()
    {
        _scrapItems.Clear();
        Sync(_run);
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
        var sorted = _items.OfType<DisplayItem>()
            .OrderBy(item => item.CoreSlot.Kind)
            .ThenByDescending(item => item.Tier)
            .ThenBy(item => item.Name, StringComparer.Ordinal)
            .ToArray();
        Array.Clear(_items);
        Array.Copy(sorted, _items, sorted.Length);
        for (var index = 0; index < _items.Length; index++)
        {
            _stashOrder[index] = _items[index]?.Core.Id;
            RefreshSlot(index);
        }
    }

    private Variant BeginDrag(int index, Control source)
    {
        if (index < 0 || _items[index] is not { } item)
            return default;
        var preview = new Control { MouseFilter = MouseFilterEnum.Ignore };
        var previewSlot = new UiInventorySlot
        {
            SizeOverride = new UiSizeOverride(Width: 80f, Height: 80f),
            Size = new Vector2(80f, 80f),
            Position = new Vector2(-40f, -40f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        previewSlot.SetIcon(LoadIcon(item.Icon), TierColor(item.Tier));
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
        foreach (var index in SlotIndices())
        {
            var invalid = source is { } dragSource && index != dragSource && !CanDrop(index, dragSource);
            if (index >= 0)
                _slots[index].SetPalette(invalid ? invalidPalette : normal);
            else
                RefreshShipFrame(index, invalid);
        }
    }

    private void RefreshShipFrame(int index, bool invalid)
    {
        var color = invalid
            ? HudPalettes.PurpleRed.Highlight
            : ItemAt(index) is not null ? HudPalettes.Gold.Secondary : HudPalettes.BlueCyan.Primary;
        ((ShaderMaterial)_shipFrames[-index - 1].Material).SetShaderParameter("edge_color", color);
    }

    private void HandleRightClick(int source, Control control, InputEvent input)
    {
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }
            || ItemAt(source) is not { } item)
            return;
        control.AcceptEvent();
        if (source < 0)
        {
            Report("Installed cores cannot be removed.");
            return;
        }
        int? target = null;
        for (var equipment = 0; equipment < ShipSlotCount; equipment++)
        {
            var index = -equipment - 1;
            if (Fits(index, item) && (target is null || ItemAt(index) is null))
            {
                target = index;
                if (ItemAt(index) is null)
                    break;
            }
        }
        if (target is { } matching)
            Drop(matching, source);
        else
            Report("No matching ship slot.");
    }

    private bool CanDrop(int target, Variant data)
    {
        if (data.VariantType != Variant.Type.Int)
            return false;
        var source = data.AsInt64();
        if (source < 0 || source >= _items.Length || source == target
            || _items[(int)source] is not { } item)
            return false;
        return Fits(target, item);
    }

    private bool Fits(int index, DisplayItem item) =>
        index >= 0 || (_ship is not null && _shipSlots[-index - 1].CoreSlot == item.CoreSlot);

    private void Drop(int target, Variant data)
    {
        if (!CanDrop(target, data))
            return;
        var source = (int)data.AsInt64();
        if (target >= 0)
        {
            (_items[source], _items[target]) = (_items[target], _items[source]);
            (_stashOrder[source], _stashOrder[target]) = (_stashOrder[target], _stashOrder[source]);
            RefreshSlot(source);
            RefreshSlot(target);
            return;
        }
        var newCore = _items[source]!;
        if (ItemAt(target) is { } oldCore)
        {
            var pilot = _selectedPilot;
            _replacementMenu.Request(_tooltips[target], () =>
            {
                if (_selectedPilot != pilot || !_tooltips[target].IsVisibleInTree()
                    || ItemAt(source)?.Core.Id != newCore.Core.Id
                    || ItemAt(target)?.Core.Id != oldCore.Core.Id)
                {
                    Report("Replacement cancelled: inventory changed.");
                    return;
                }
                RequestInstall(newCore, target, oldCore.Core.Id);
            }, "Older core will be destroyed");
            return;
        }
        RequestInstall(newCore, target, null);
    }

    private void RequestInstall(DisplayItem item, int target, string? expectedCoreId)
    {
        var request = InstallRequested ?? throw new InvalidOperationException("Inventory has no install intent handler.");
        if (_ship is null)
        {
            Report("This pilot has no assigned ship.");
            return;
        }
        if (request(item.Core.Id, _ship.Id, _shipSlots[-target - 1].CoreSlot, expectedCoreId))
        {
            _feedback.Text = "";
            Sync(_run);
            PlayInstallSound();
        }
    }

    private void Report(string message)
    {
        _feedback.Text = message;
        GameLog.Log($"[inventory] {message}");
    }

    private void PlayInstallSound()
    {
        var sounds = Random.Shared.Next(4) == 0 ? _longInstallSounds : _installSounds;
        _installSoundPlayer.Stream = sounds[Random.Shared.Next(sounds.Length)];
        _installSoundPlayer.Play();
    }

    private void RefreshSlot(int index)
    {
        var item = ItemAt(index);
        if (index < 0)
        {
            var invalid = _dragSource is { } source && index != source && !CanDrop(index, source);
            RefreshShipFrame(index, invalid);
        }
        if (item is not null)
        {
            SetSlotIcon(index, LoadIcon(item.Icon), TierColor(item.Tier));
            _tooltips[index].SetTooltip(new HudTooltipContent(
                item.Name, index < 0 ? "Destroyed on replacement" : "") { Rows = item.Modifiers });
        }
        else if (index < 0)
        {
            var shipSlot = _shipSlots[-index - 1];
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
        if (index >= 0)
        {
            _slots[index].SetIcon(texture, color);
            return;
        }
        var icon = _shipIcons[-index - 1];
        icon.Texture = texture;
        icon.Modulate = color;
    }

    private static Texture2D LoadIcon(string path)
    {
        return GD.Load<Texture2D>(path)
            ?? throw new InvalidOperationException($"Could not load core icon '{path}'.");
    }

    internal static Color TierColor(int tier) =>
        tier switch
        {
            1 => new Color(0.42f, 1f, 0.52f),
            2 => new Color(0.38f, 0.62f, 1f),
            3 => new Color(0.72f, 0.42f, 1f),
            4 => new Color(1f, 0.82f, 0.28f),
            _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown core tier."),
        };

    private sealed record ShipSlot(string Name, string EmptyIconPath, CoreSlot CoreSlot);
}
