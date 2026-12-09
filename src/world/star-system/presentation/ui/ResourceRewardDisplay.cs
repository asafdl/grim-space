using Godot;
using GrimSpace.Components;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

public static class ResourceRewardDisplay
{
	private const int IconSize = 16;
	private const int AmountMinimumWidth = 40;

	public static string FormatListDetailBbcode(ResourceBundle reward)
	{
		if (reward.IsEmpty)
			return string.Empty;

		var payouts = reward
			.OrderBy(entry => entry.Key)
			.Select(entry =>
				$"{entry.Value} [img={IconSize}x{IconSize}]{ResourceIconCatalog.IconPath(entry.Key)}[/img]");
		return string.Join(", ", payouts);
	}

	public static string FormatEstimatedDistanceBbcode(int fuel) =>
		$"Est distance: {fuel} [img={IconSize}x{IconSize}]{ResourceIconCatalog.IconPath(ResourceId.Fuel)}[/img]";

	public static HBoxContainer CreateInline(
		ResourceBundle reward,
		params (Texture2D Texture, HudTooltipContent Tooltip)[] extraIcons)
	{
		var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		row.AddThemeConstantOverride("separation", 12);
		if (!reward.IsEmpty)
		{
			var label = new RichTextLabel
			{
				BbcodeEnabled = true,
				FitContent = true,
				ScrollActive = false,
				AutowrapMode = TextServer.AutowrapMode.Off,
				MouseFilter = Control.MouseFilterEnum.Ignore,
				SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
				Text = FormatListDetailBbcode(reward)
					+ (extraIcons.Length > 0 ? @" \\" : ""),
				ThemeTypeVariation = HudStyles.InformativeItemDescriptionRichTextLabelType,
			};
			label.AddThemeFontSizeOverride("normal_font_size", 16);
			row.AddChild(label);
		}

		foreach (var icon in extraIcons)
		{
			var host = new HudTooltipHost
			{
				MouseFilter = Control.MouseFilterEnum.Pass,
				SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			};
			host.SetTooltip(icon.Tooltip);
			host.AddChild(new TextureRect
			{
				Texture = icon.Texture,
				CustomMinimumSize = new Vector2(IconSize, IconSize),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore,
			});
			row.AddChild(host);
		}

		return row;
	}

	public static Control CreateCompact(ResourceBundle reward)
	{
		var column = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
		};
		column.AddThemeConstantOverride("separation", 4);

		foreach (var (id, amount) in reward.OrderBy(entry => entry.Key))
			column.AddChild(CreateEntry(id, amount));

		return column;
	}

	private static Control CreateEntry(ResourceId id, int amount)
	{
		var host = new HudTooltipHost
		{
			MouseFilter = Control.MouseFilterEnum.Stop,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
		};
		host.SetTooltip(ResourceIconCatalog.Tooltip(id));

		var row = new HBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
		};
		row.AddThemeConstantOverride("separation", 4);
		host.AddChild(row);

		row.AddChild(new TextureRect
		{
			Texture = GD.Load<Texture2D>(ResourceIconCatalog.IconPath(id)),
			CustomMinimumSize = new Vector2(IconSize, IconSize),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
		});

		var amountLabel = new Label
		{
			Text = amount.ToString(),
			CustomMinimumSize = new Vector2(AmountMinimumWidth, IconSize),
			HorizontalAlignment = HorizontalAlignment.Right,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			VerticalAlignment = VerticalAlignment.Center,
		};
		HudStyles.ApplyTextRole(amountLabel, HudTextRole.Success);
		row.AddChild(amountLabel);

		return host;
	}

}
