using Godot;
using GrimSpace.Components;
using GrimSpace.Core.Log;
using GrimSpace.Ui.Components;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Pilots;
using GrimSpace.Presentation;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Resources;
using DisplayItem = GrimSpace.Presentation.CoreItemPresentation.Item;

namespace GrimSpace.World.StarSystem.Presentation.Facilities;

public sealed partial class CoreMerchantHudOverlay : Control
{
    private const int Columns = 5;
    private const int SlotCount = Inventory.MaxStashCores;
    private const float SlotSize = 64f;
    private const int ScrollbarGutter = 20;
    private readonly DisplayItem?[] _fleetItems = new DisplayItem?[SlotCount];
    private readonly DisplayItem?[] _wares = new DisplayItem?[SlotCount];
    private readonly UiInventorySlot[] _fleetSlots = new UiInventorySlot[SlotCount];
    private readonly UiInventorySlot[] _merchantSlots = new UiInventorySlot[SlotCount];
    private readonly HudTooltipHost[] _fleetTooltips = new HudTooltipHost[SlotCount];
    private readonly HudTooltipHost[] _merchantTooltips = new HudTooltipHost[SlotCount];
    private ModalShell _shoppingShell = null!;
    private FleetInventoryHudOverlay? _fullInventory;
    private bool _merchantOpen = true;
    private int? _dragSource;
    private State _run = null!;
    private LeadSaleMerchantEndpoint _endpoint = null!;
    private readonly Dictionary<int, CoreMerchantStock.Offering> _offers = [];
    private GridContainer _fleetGrid = null!;
    private int _fleetSlotCount;
    private Label _feedback = null!;
    private Label _balances = null!;

    public event Action<CoreMerchantStock.Offering>? PurchaseRequested;
    public event Func<string, string, CoreSlot, string?, bool>? InstallRequested;
    public event Func<IReadOnlyList<string>, bool>? ScrapRequested;
    public event Action<string, EPilotSkillId>? SkillLearnRequested;
    public event Action<string, string, string>? IdentityEdited;
    public event Action<string>? PaletteRandomizeRequested;
    public event Action<string>? DismissRequested;
    public event Action? Closed;
    public bool IsOpen => IsNodeReady() && Visible
        && (_merchantOpen ? _shoppingShell.IsOpen : _fullInventory?.IsOpen == true);
    public bool TryHandleInput(InputEvent input) => IsOpen
        && (_merchantOpen ? _shoppingShell.TryHandleInput(input) : _fullInventory!.TryHandleInput(input));

    public void Open(State run, string title, string contractId)
    {
        _run = run;
        _endpoint = new LeadSaleMerchantEndpoint(contractId);
        Visible = true;
        _merchantOpen = true;
        _fullInventory?.SetViewVisible(false);
        _shoppingShell.Open("CORE MERCHANT", title);
        Sync(run);
    }

    public void Sync(State run)
    {
        if (!IsOpen)
            return;
        _run = run;
        _feedback.Text = "";
        _offers.Clear();
        Array.Clear(_wares);
        foreach (var offer in CoreMerchantStock.AvailableFor(run.StarSystem.Map, _endpoint))
        {
            _offers.Add(offer.Slot, offer);
            _wares[offer.Slot] = CoreItemPresentation.Create(offer.Item);
        }
        Array.Clear(_fleetItems);
        var stash = run.ItemInventory.StashCoresOwnedBy(State.PlayerFleetUnitId);
        for (var index = 0; index < stash.Count; index++)
            _fleetItems[index] = CoreItemPresentation.Create(stash[index]);
        while (_fleetSlotCount < System.Math.Max(FleetInventoryHudOverlay.MinimumStashSlots, stash.Count))
            AddInventorySlot(_fleetGrid, HudPalettes.BlueCyan, merchant: false, _fleetSlotCount++);
        for (var index = 0; index < _fleetSlotCount; index++)
            RefreshSlot(index, merchant: false);
        for (var index = 0; index < FleetInventoryHudOverlay.MinimumStashSlots; index++)
            RefreshSlot(index, merchant: true);
        var resources = run.StarSystem.Map.PlayerResources;
        _balances.Text =
            $"Credits: {resources.GetBalance(ResourceId.Credits)}   Alloy: {resources.GetBalance(ResourceId.ScrapAlloy)}   " +
            $"Industrial cores: {resources.GetBalance(ResourceId.IndustrialCore)}   Stash: {stash.Count}/{Inventory.MaxStashCores}";
        _fullInventory?.Sync(run);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var shell = new ModalShell(HudThemeFamily.Informative);
        _shoppingShell = shell;
        AddChild(shell);
        shell.SetPanelMinimumSize(new Vector2(1000f, 850f));
        shell.SetDismissVisible(true);
        shell.SetBodyScrollingEnabled(false);
        shell.SetCloseRequestHandler(() =>
            _fullInventory is null || _fullInventory.RequestCloseFrom(shell.CloseAnchor, shell.Close));
        shell.Closed += () =>
        {
            _merchantOpen = false;
            Visible = false;
            Closed?.Invoke();
        };
        var panels = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        panels.AddThemeConstantOverride("separation", 24);
        panels.AddChild(CreateInventory("FLEET INVENTORY", HudPalettes.BlueCyan, false));
        panels.AddChild(HudWidgets.CreateCenteredDivider(
            360f, HudPalettes.WithAlpha(HudPalettes.BlueCyan.Secondary, 0.55f)));
        panels.AddChild(CreateInventory("MERCHANT WARES", HudPalettes.PurpleRed, true));
        shell.SetFooterCenterContent(CreateViewToggle("←", "Expand fleet", ShowFullInventory));
        _feedback = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        var body = new VBoxContainer();
        _balances = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        HudStyles.ApplyTextRole(_balances, HudTextRole.Metadata);
        body.AddChild(_balances);
        body.AddChild(panels);
        body.AddChild(_feedback);
        shell.SetBody(body);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        Visible = false;
    }

    private void ShowFullInventory()
    {
        _merchantOpen = false;
        _shoppingShell.Visible = false;
        if (_fullInventory is null)
        {
            _fullInventory = new FleetInventoryHudOverlay
            {
                Name = "FullInventory",
                AnchorRight = 1f,
                AnchorBottom = 1f,
                GrowHorizontal = GrowDirection.Both,
                GrowVertical = GrowDirection.Both,
                MouseFilter = MouseFilterEnum.Ignore,
                ShowMerchantDivider = true,
            };
            _fullInventory.Closed += () =>
            {
                Visible = false;
                Closed?.Invoke();
            };
            _fullInventory.InstallRequested += (core, ship, slot, expected) =>
                (InstallRequested ?? throw new InvalidOperationException("Missing core install handler."))(core, ship, slot, expected);
            _fullInventory.ScrapRequested += cores =>
                (ScrapRequested ?? throw new InvalidOperationException("Missing core scrap handler."))(cores);
            _fullInventory.SkillLearnRequested += (pilot, skill) => SkillLearnRequested?.Invoke(pilot, skill);
            _fullInventory.IdentityEdited += (pilot, name, nickname) => IdentityEdited?.Invoke(pilot, name, nickname);
            _fullInventory.PaletteRandomizeRequested += pilot => PaletteRandomizeRequested?.Invoke(pilot);
            _fullInventory.DismissRequested += pilot => DismissRequested?.Invoke(pilot);
            AddChild(_fullInventory);
            _fullInventory.Open(_run, _run.PilotRegistry.All.First().Id, showInventory: true);
            _fullInventory.SetFooterCenterContent(CreateViewToggle("→", "Return to merchant", ShowMerchant));
        }
        else
        {
            _fullInventory.SetViewVisible(true);
            _fullInventory.Sync(_run);
        }
    }

    private void ShowMerchant()
    {
        if (_fullInventory is null)
            throw new InvalidOperationException("The full inventory is not open.");
        _fullInventory.SetViewVisible(false);
        _merchantOpen = true;
        _shoppingShell.Visible = true;
        Sync(_run);
    }

    private static Control CreateViewToggle(string arrow, string tooltipText, Action pressed)
    {
        var footer = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var button = new UiButton(arrow)
        {
            SizeOverride = new UiSizeOverride(Width: 64f, Height: 44f),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
        };
        button.SetVisual(UiButtonVisual.Compact);
        button.Pressed += pressed;
        var tooltip = new HudTooltipHost
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = MouseFilterEnum.Pass,
        };
        tooltip.SetTooltip(tooltipText);
        button.AddChild(tooltip);
        footer.AddChild(button);
        return footer;
    }

    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd || _dragSource is not { } source)
            return;
        _dragSource = null;
        RefreshSlot(source, merchant: true);
    }

    private Control CreateInventory(string heading, HudPalette palette, bool merchant)
    {
        var section = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        if (!merchant)
            ConfigureFleetDrop(section);
        var title = new Label
        {
            Text = heading,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        HudStyles.ApplyTextRole(title, HudTextRole.Emphasis);
        title.AddThemeColorOverride("font_color", merchant ? palette.Title : palette.Primary);
        section.AddChild(title);
        var grid = new GridContainer { Columns = Columns, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        grid.AddThemeConstantOverride("h_separation", 0);
        grid.AddThemeConstantOverride("v_separation", 0);
        if (!merchant)
            ConfigureFleetDrop(grid);
        if (!merchant)
            _fleetGrid = grid;
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(Columns * SlotSize + ScrollbarGutter, 400f),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        ModalShell.ApplyScrollBarPalette(scroll, palette);
        scroll.AddChild(grid);
        var scrollMargin = new MarginContainer { MouseFilter = MouseFilterEnum.Pass };
        scrollMargin.AddThemeConstantOverride("margin_left", ScrollbarGutter);
        scrollMargin.AddChild(scroll);
        section.AddChild(scrollMargin);
        for (var index = 0; index < FleetInventoryHudOverlay.MinimumStashSlots; index++)
        {
            AddInventorySlot(grid, palette, merchant, index);
        }
        if (!merchant)
            _fleetSlotCount = FleetInventoryHudOverlay.MinimumStashSlots;
        return section;
    }

    private void AddInventorySlot(GridContainer grid, HudPalette palette, bool merchant, int index)
    {
        var slotPrefix = merchant ? "MerchantSlot" : "FleetSlot";
        var slotIndex = index;
        var slot = new UiInventorySlot(palette)
        {
            Name = $"{slotPrefix}{index}",
            SizeOverride = new UiSizeOverride(Width: SlotSize, Height: SlotSize),
        };
        var tooltip = new HudTooltipHost
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = MouseFilterEnum.Pass,
        };
        slot.AddChild(tooltip);
        if (merchant)
        {
            _merchantSlots[index] = slot;
            _merchantTooltips[index] = tooltip;
            ConfigureMerchantDrag(slot, slotIndex, tooltip);
            ConfigureMerchantDrag(tooltip, slotIndex, tooltip);
            tooltip.GuiInput += input =>
            {
                if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }
                    || _wares[slotIndex] is null)
                    return;
                tooltip.AcceptEvent();
                Purchase(slotIndex);
            };
        }
        else
        {
            _fleetSlots[index] = slot;
            _fleetTooltips[index] = tooltip;
            ConfigureFleetDrop(slot);
            ConfigureFleetDrop(tooltip);
        }
        RefreshSlot(index, merchant);
        grid.AddChild(slot);
    }

    private void ConfigureMerchantDrag(Control control, int index, Control source) =>
        control.SetDragForwarding(
            Callable.From<Vector2, Variant>(_ => BeginDrag(index, source)), default, default);

    private void ConfigureFleetDrop(Control control) =>
        control.SetDragForwarding(
            default,
            Callable.From<Vector2, Variant, bool>((_, data) => CanPurchase(data)),
            Callable.From<Vector2, Variant>((_, data) =>
            {
                if (CanPurchase(data))
                    Purchase((int)data.AsInt64());
                else
                {
                    _feedback.Text = "Purchase rejected: ware is no longer available.";
                    GameLog.Log("[merchant] Purchase rejected: invalid or unavailable ware.");
                }
            }));

    private Variant BeginDrag(int index, Control source)
    {
        if (_wares[index] is not { } item)
            return default;
        var preview = new Control { MouseFilter = MouseFilterEnum.Ignore };
        var slot = new UiInventorySlot(HudPalettes.PurpleRed)
        {
            SizeOverride = new UiSizeOverride(Width: SlotSize, Height: SlotSize),
            Size = Vector2.One * SlotSize,
            Position = Vector2.One * (-SlotSize / 2f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        slot.SetIcon(LoadIcon(item), FleetInventoryHudOverlay.TierColor(item.Tier));
        preview.AddChild(slot);
        source.SetDragPreview(preview);
        _dragSource = index;
        _merchantSlots[index].SetIcon(null);
        return index;
    }

    private bool CanPurchase(Variant data) =>
        _merchantOpen && data.VariantType == Variant.Type.Int
        && data.AsInt64() >= 0 && data.AsInt64() < SlotCount
        && _wares[(int)data.AsInt64()] is not null;

    private void Purchase(int index)
    {
        if (!_merchantOpen || _wares[index] is null)
        {
            _feedback.Text = "Purchase rejected: ware is no longer available.";
            GameLog.Log("[merchant] Purchase rejected: ware is no longer available.");
            return;
        }
        if (_run.ItemInventory.StashCoresOwnedBy(State.PlayerFleetUnitId).Count >= Inventory.MaxStashCores)
        {
            _feedback.Text = $"Fleet stash is full ({Inventory.MaxStashCores} cores).";
            return;
        }
        var offer = _offers[index];
        (PurchaseRequested ?? throw new InvalidOperationException("Missing merchant purchase handler."))(offer);
    }

    private void RefreshSlot(int index, bool merchant)
    {
        var item = merchant ? _wares[index] : _fleetItems[index];
        var slot = merchant ? _merchantSlots[index] : _fleetSlots[index];
        var tooltip = merchant ? _merchantTooltips[index] : _fleetTooltips[index];
        if (item is null)
        {
            slot.SetIcon(null);
            tooltip.SetTooltip("");
            return;
        }
        slot.SetIcon(LoadIcon(item), FleetInventoryHudOverlay.TierColor(item.Tier));
        tooltip.SetTooltip(new HudTooltipContent(item.Name,
            merchant && _offers.TryGetValue(index, out var offer) ? CoreItemPresentation.PriceLine(offer.Cost) : "")
        {
            Rows = item.Modifiers,
        });
    }

    private static Texture2D LoadIcon(DisplayItem item)
    {
        var path = item.Icon;
        return GD.Load<Texture2D>(path)
            ?? throw new InvalidOperationException($"Could not load core icon '{path}'.");
    }
}
