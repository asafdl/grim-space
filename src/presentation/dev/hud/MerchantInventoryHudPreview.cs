using Godot;
using GrimSpace.Components;
using GrimSpace.Core.Log;
using GrimSpace.Ui.Components;
using PreviewItem = GrimSpace.Presentation.Dev.Hud.InventoryHudPreview.PreviewItem;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class MerchantInventoryHudPreview : Control
{
	private const int Columns = 5;
	private const int SlotCount = InventoryHudPreview.StashSize;
	private const float SlotSize = 64f;
	private readonly PreviewItem?[] _fleetItems = new PreviewItem?[SlotCount];
	private readonly PreviewItem?[] _wares = new PreviewItem?[SlotCount];
	private readonly UiInventorySlot[] _fleetSlots = new UiInventorySlot[SlotCount];
	private readonly UiInventorySlot[] _merchantSlots = new UiInventorySlot[SlotCount];
	private readonly HudTooltipHost[] _fleetTooltips = new HudTooltipHost[SlotCount];
	private readonly HudTooltipHost[] _merchantTooltips = new HudTooltipHost[SlotCount];
	private ModalShell _shoppingShell = null!;
	private InventoryHudPreview? _fullInventory;
	private bool _merchantOpen = true;
	private int? _dragSource;

	public override void _Ready()
	{
		Array.Copy(InventoryHudPreview.Examples, _fleetItems, InventoryHudPreview.Examples.Length);
		Array.Copy(InventoryHudPreview.Examples, _wares, InventoryHudPreview.Examples.Length);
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
		};
		var panels = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			SizeFlagsVertical = SizeFlags.ExpandFill,
		};
		panels.AddThemeConstantOverride("separation", 24);
		panels.AddChild(CreateInventory("FLEET INVENTORY", "FleetSlot", HudPalettes.BlueCyan, false));
		panels.AddChild(HudWidgets.CreateCenteredDivider(
			360f, HudPalettes.WithAlpha(HudPalettes.BlueCyan.Secondary, 0.55f)));
		panels.AddChild(CreateInventory("MERCHANT WARES", "MerchantSlot", HudPalettes.PurpleRed, true));
		shell.SetBody(panels);
		panels.SizeFlagsVertical = SizeFlags.ExpandFill;
		shell.SetFooterCenterContent(CreateViewToggle("←", "Expand fleet", ShowFullInventory));
		shell.Open("MERCHANT");
	}

	private void ShowFullInventory()
	{
		_merchantOpen = false;
		_shoppingShell.Visible = false;
		if (_fullInventory is null)
		{
			_fullInventory = new InventoryHudPreview
			{
				Name = "FullInventory",
				AnchorRight = 1f,
				AnchorBottom = 1f,
				GrowHorizontal = GrowDirection.Both,
				GrowVertical = GrowDirection.Both,
				MouseFilter = MouseFilterEnum.Ignore,
				ShowMerchantDivider = true,
			};
			_fullInventory.SetInitialStash(_fleetItems);
			_fullInventory.Closed += () => Visible = false;
			AddChild(_fullInventory);
			_fullInventory.SetFooterCenterContent(CreateViewToggle("→", "Return to merchant", ShowMerchant));
		}
		else
		{
			_fullInventory.UpdateStash(_fleetItems);
			_fullInventory.SetViewVisible(true);
		}
	}

	private void ShowMerchant()
	{
		if (_fullInventory is null)
			throw new InvalidOperationException("The full inventory is not open.");
		var stash = _fullInventory.CaptureStash();
		Array.Copy(stash, _fleetItems, SlotCount);
		for (var index = 0; index < SlotCount; index++)
			RefreshSlot(index, merchant: false);
		_fullInventory.SetViewVisible(false);
		_merchantOpen = true;
		_shoppingShell.Visible = true;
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

	private Control CreateInventory(string heading, string slotPrefix, HudPalette palette, bool merchant)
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
		section.AddChild(grid);
		for (var index = 0; index < SlotCount; index++)
		{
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
		return section;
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
					GameLog.Log("[merchant preview] Purchase rejected: invalid or unavailable ware.");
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
		slot.SetIcon(LoadIcon(item), InventoryHudPreview.TierColor(item.Tier));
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
		if (!_merchantOpen || _wares[index] is not { } item)
		{
			GameLog.Log("[merchant preview] Purchase rejected: ware is no longer available.");
			return;
		}
		var target = Array.FindIndex(_fleetItems, candidate => candidate is null);
		if (target < 0)
		{
			GameLog.Log("[merchant preview] Purchase rejected: fleet inventory is full.");
			return;
		}
		_fleetItems[target] = item;
		_wares[index] = null;
		RefreshSlot(index, merchant: true);
		RefreshSlot(target, merchant: false);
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
		slot.SetIcon(LoadIcon(item), InventoryHudPreview.TierColor(item.Tier));
		tooltip.SetTooltip(new HudTooltipContent(item.Name, "") { Rows = item.Modifiers });
	}

	private static Texture2D LoadIcon(PreviewItem item)
	{
		var path = InventoryHudPreview.IconRoot + item.Icon;
		return GD.Load<Texture2D>(path)
			?? throw new InvalidOperationException($"Could not load preview core icon '{path}'.");
	}
}
