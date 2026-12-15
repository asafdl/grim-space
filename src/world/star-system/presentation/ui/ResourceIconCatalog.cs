using Godot;
using GrimSpace.Components;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

public static class ResourceIconCatalog
{
	public static string DisplayName(ResourceId id) =>
		id switch
		{
			ResourceId.Credits => "Credits",
			ResourceId.ScrapAlloy => "Scrap Alloy",
			ResourceId.IndustrialCore => "Industrial Core",
			ResourceId.Fuel => "Fuel",
			_ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
		};

	public static HudTooltipContent Tooltip(ResourceId id) =>
		id switch
		{
			ResourceId.Fuel => new HudTooltipContent(
				"Fuel",
				"When out of fuel, your ships will start taking damage, as they can no longer manuever properly."),
			_ => new HudTooltipContent(DisplayName(id), ""),
		};

	public static string IconPath(ResourceId id) => HudTooltipIconCatalog.Resolve(id.ToString()).Path;

	public static ResourceRail CreateRail(ResourceId id)
	{
		var icon = HudTooltipIconCatalog.Resolve(id.ToString());
		return new ResourceRail(icon.Color, icon.Path, slimBorder: true);
	}
}
