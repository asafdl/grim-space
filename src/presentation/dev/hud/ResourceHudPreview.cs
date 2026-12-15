using Godot;
using GrimSpace.Components;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class ResourceHudPreview : CenterContainer
{
	private static readonly (ResourceId Id, string LegacyFile, string Amount, Color LegacyColor)[] Samples =
	[
		(ResourceId.Credits, "credits.svg", "500", new Color(0.95f, 0.76f, 0.25f)),
		(ResourceId.ScrapAlloy, "scrap-alloy.svg", "100", new Color(0.62f, 0.68f, 0.78f)),
		(ResourceId.IndustrialCore, "industrial-core.svg", "0", new Color(0.95f, 0.5f, 0.22f)),
		(ResourceId.Fuel, "fuel.png", "100", new Color(0.3f, 0.82f, 0.62f)),
	];

	public override void _Ready()
	{
		var layout = new VBoxContainer();
		AddChild(layout);
		var columns = new HBoxContainer();
		columns.AddThemeConstantOverride("separation", 24);
		layout.AddChild(columns);
		AddColumn(columns, "DARK", new ColorRect { Color = new Color("#101b2a") });
		AddColumn(columns, "BRIGHT", new ColorRect { Color = new Color("#ffdfaa") });
		AddColumn(columns, "BUSY", new TextureRect
		{
			Texture = LoadTexture("res://assets/backgrounds/HangarGrimdarkHardEdges.png"),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
		});
		layout.AddChild(CreateInlineExamples());
	}

	private static Control CreateInlineExamples()
	{
		var bundle = ResourceBundle.Create((ResourceId.Credits, 500), (ResourceId.ScrapAlloy, 100),
			(ResourceId.IndustrialCore, 3), (ResourceId.Fuel, 75));
		var costs = ResourceCostDisplay.CreatePrefixed("Cost: ", bundle);
		var rewards = ResourceRewardDisplay.CreateInline(bundle);
		var distance = new RichTextLabel
		{
			BbcodeEnabled = true,
			FitContent = true,
			ScrollActive = false,
			Text = ResourceRewardDisplay.FormatEstimatedDistanceBbcode(75),
		};
		var tooltip = HudTooltipCard.Create(new HudTooltipContent("Resources",
			"[icon: Credits, text: 500]  [icon: ScrapAlloy, text: 100]  "
			+ "[icon: IndustrialCore, text: 3]  [icon: Fuel, text: 75]"), HudPalettes.BlueCyan);
		var examples = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
		examples.AddChild(costs);
		examples.AddChild(rewards);
		examples.AddChild(distance);
		examples.AddChild(tooltip);
		return examples;
	}

	private static void AddColumn(Container parent, string title, Control background)
	{
		var column = new PanelContainer { CustomMinimumSize = new Vector2(560, 800) };
		parent.AddChild(column);
		column.AddChild(background);
		var rows = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		rows.AddThemeConstantOverride("separation", 20);
		column.AddChild(rows);
		rows.AddChild(Caption(title));

		var rails = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		rows.AddChild(rails);
		foreach (var legacy in new[] { true, false })
		{
			var variant = legacy ? "LEGACY" : "CURRENT";
			var stack = new VBoxContainer();
			stack.AddThemeConstantOverride("separation", 1);
			rails.AddChild(stack);
			stack.AddChild(Caption(variant + "  /  HUD"));
			rows.AddChild(Caption(variant + "  /  22, 36, 96 PX"));
			var icons = new GridContainer { Columns = Samples.Length, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
			icons.AddThemeConstantOverride("h_separation", 32);
			icons.AddThemeConstantOverride("v_separation", 12);
			rows.AddChild(icons);

			var textures = new List<Texture2D>();
			foreach (var (id, legacyFile, amount, legacyColor) in Samples)
			{
				var path = legacy ? $"res://assets/ui/resources/{legacyFile}" : ResourceIconCatalog.IconPath(id);
				textures.Add(LoadTexture(path));
				var rail = legacy ? new ResourceRail(legacyColor, path) : ResourceIconCatalog.CreateRail(id);
				rail.SetValueText(amount);
				stack.AddChild(rail);
			}

			foreach (var size in new[] { 22, 36, 96 })
			foreach (var texture in textures)
			{
				icons.AddChild(new TextureRect
				{
					Texture = texture,
					CustomMinimumSize = new Vector2(size, size),
					SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					TextureFilter = TextureFilterEnum.Linear,
				});
			}
		}
	}

	private static Texture2D LoadTexture(string path) =>
		GD.Load<Texture2D>(path) ?? throw new InvalidOperationException($"Missing preview texture: {path}");

	private static Label Caption(string text)
	{
		var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
		label.AddThemeFontSizeOverride("font_size", 22);
		label.AddThemeColorOverride("font_outline_color", Colors.Black);
		label.AddThemeConstantOverride("outline_size", 6);
		return label;
	}
}
