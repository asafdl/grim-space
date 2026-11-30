using Godot;
using GrimSpace.Components;
using GrimSpace.Presentation;
using GrimSpace.Run.Items;
using GrimSpace.Ui.Components;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Battle.Presentation.Ui;

public sealed partial class BattleVictoryLootPanel : Control
{
	private readonly VBoxContainer _lootBody;
	private readonly HBoxContainer _resourceRow;
	private IReadOnlyList<CoreItem?> _cores = [];

	public event Action<string>? ScrapRequested;

	public BattleVictoryLootPanel()
	{
		Name = "ItemDropsContainer";
		CustomMinimumSize = new Vector2(420f, 480f);
		SizeFlagsVertical = SizeFlags.ShrinkCenter;
		MouseFilter = MouseFilterEnum.Ignore;
		var panel = new UiContainer(HudPalettes.BlueCyan)
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
		};
		panel.SetVisual(UiContainerVisual.Technical);
		AddChild(panel);
		var margin = new MarginContainer { AnchorRight = 1f, AnchorBottom = 1f };
		margin.AddThemeConstantOverride("margin_left", panel.ContentMarginLeft);
		margin.AddThemeConstantOverride("margin_right", panel.ContentMarginRight);
		margin.AddThemeConstantOverride("margin_top", panel.ContentMarginTop + 16);
		margin.AddThemeConstantOverride("margin_bottom", panel.ContentMarginBottom);
		panel.AddChild(margin);
		var column = HudWidgets.CreateCardList();
		margin.AddChild(column);
		var heading = new Label
		{
			Text = "LOOT",
			HorizontalAlignment = HorizontalAlignment.Center,
			ThemeTypeVariation = "Title",
			MouseFilter = MouseFilterEnum.Ignore,
		};
		heading.AddThemeFontSizeOverride("font_size", 28);
		heading.AddThemeColorOverride("font_color", panel.HeaderTitleColor);
		column.AddChild(heading);
		var scroll = new ScrollContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		ModalShell.ApplyScrollBarPalette(scroll, HudPalettes.BlueCyan);
		column.AddChild(scroll);
		_lootBody = HudWidgets.CreateCardList();
		scroll.AddChild(_lootBody);
		var footer = new HBoxContainer();
		column.AddChild(footer);
		var resourceTheme = new Theme();
		resourceTheme.SetColor(
			"font_color", HudStyles.TextVariation(HudTextRole.Success), HudPalettes.BlueCyan.Primary);
		_resourceRow = new HBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Theme = resourceTheme,
		};
		footer.AddChild(_resourceRow);
		var scrapHost = new Control { CustomMinimumSize = new Vector2(80f, 80f) };
		footer.AddChild(scrapHost);
		var scrapTarget = CoreScrapUi.CreateScrapTarget(
			"InstantScrapTarget",
			80f,
			Callable.From<Vector2, Variant, bool>((_, data) => CanScrap(data)),
			Callable.From<Vector2, Variant>((_, data) => Scrap(data)));
		scrapTarget.SetTooltip("Scrap instantly: 30 alloy per tier; T4 also gives 1 industrial core. No undo.");
		scrapHost.AddChild(scrapTarget);
	}

	public void SetLoot(IReadOnlyList<CoreItem?> cores, ResourceBundle resources, bool showLoot)
	{
		ArgumentNullException.ThrowIfNull(cores);
		ArgumentNullException.ThrowIfNull(resources);
		_cores = cores.ToArray();
		foreach (var child in _lootBody.GetChildren())
		{
			_lootBody.RemoveChild(child);
			child.QueueFree();
		}
		foreach (var child in _resourceRow.GetChildren())
		{
			_resourceRow.RemoveChild(child);
			child.QueueFree();
		}
		Visible = showLoot;
		if (!showLoot)
			return;

		var grid = new GridContainer { Columns = 4 };
		grid.AddThemeConstantOverride("h_separation", 0);
		grid.AddThemeConstantOverride("v_separation", 0);
		_lootBody.AddChild(grid);
		var slots = System.Math.Max(12, _cores.Count);
		for (var index = 0; index < slots; index++)
		{
			var slot = new UiInventorySlot
			{
				Name = $"LootSlot{index}",
				SizeOverride = new UiSizeOverride(80f, 80f),
				MouseDefaultCursorShape = CursorShape.Arrow,
			};
			grid.AddChild(slot);
			if (index >= _cores.Count || _cores[index] is not { } core)
				continue;

			var item = CoreItemPresentation.Create(core);
			var tier = CoreItemPresentation.TierColor(item.Tier);
			slot.SetIcon(
				GD.Load<Texture2D>(item.Icon)
					?? throw new InvalidOperationException($"Could not load core icon '{item.Icon}'."),
				new Color(tier.Red, tier.Green, tier.Blue));
			var tooltip = new HudTooltipHost
			{
				AnchorRight = 1f,
				AnchorBottom = 1f,
				MouseFilter = MouseFilterEnum.Pass,
			};
			tooltip.SetTooltip(new HudTooltipContent(item.Name, $"Tier {item.Tier}")
			{
				Rows = item.Modifiers,
			});
			slot.AddChild(tooltip);
			slot.SetDragForwarding(
				Callable.From<Vector2, Variant>(_ => CoreScrapUi.SetDragPreview(slot, core)),
				default,
				default);
			tooltip.SetDragForwarding(
				Callable.From<Vector2, Variant>(_ => CoreScrapUi.SetDragPreview(tooltip, core)),
				default,
				default);
		}

		if (!resources.IsEmpty)
			_resourceRow.AddChild(ResourceRewardDisplay.CreateCompact(resources));
	}

	private bool CanScrap(Variant data) =>
		Visible
		&& data.VariantType == Variant.Type.String
		&& _cores.Any(core => core?.Id == data.AsString());

	private void Scrap(Variant data)
	{
		if (!CanScrap(data))
			throw new InvalidOperationException("The dragged core is no longer available to scrap.");
		var request = ScrapRequested
			?? throw new InvalidOperationException("Loot panel has no scrap intent handler.");
		request(data.AsString());
	}
}
