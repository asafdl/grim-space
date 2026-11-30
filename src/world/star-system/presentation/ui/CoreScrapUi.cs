using Godot;
using GrimSpace.Components;
using GrimSpace.Presentation;
using GrimSpace.Run.Items;
using GrimSpace.Ui.Components;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

internal static class CoreScrapUi
{
	public static HudTooltipHost CreateScrapTarget(
		string name,
		float size,
		Callable canDrop,
		Callable drop)
	{
		var target = new HudTooltipHost
		{
			Name = name,
			AnchorLeft = 1f,
			AnchorRight = 1f,
			OffsetLeft = -size,
			OffsetTop = 0f,
			OffsetRight = 0f,
			OffsetBottom = size,
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		target.SetTooltip("Scrap can");
		target.AddChild(CreateDropTargetBackground(Vector2.One * 8f, 64f));
		target.AddChild(ShipBox.Frame(Vector2.One * 8f, 64f, HudPalettes.PurpleRed.Secondary));
		var icon = new TextureRect
		{
			Name = "ScrapIcon",
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			Texture = GD.Load<Texture2D>("res://assets/ui/items/scrap.png")
				?? throw new InvalidOperationException("Could not load scrap icon."),
			Position = Vector2.One * 20f,
			Size = Vector2.One * 40f,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Modulate = HudPalettes.PurpleRed.Secondary,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		target.AddChild(icon);
		target.SetDragForwarding(default, canDrop, drop);
		return target;
	}

	public static Variant SetDragPreview(Control source, CoreItem core)
	{
		var display = CoreItemPresentation.Create(core);
		var tier = CoreItemPresentation.TierColor(core.Tier);
		var preview = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		var slot = new UiInventorySlot
		{
			SizeOverride = new UiSizeOverride(80f, 80f),
			Size = new Vector2(80f, 80f),
			Position = new Vector2(-40f, -40f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		slot.SetIcon(
			GD.Load<Texture2D>(display.Icon)
				?? throw new InvalidOperationException($"Could not load core icon '{display.Icon}'."),
			new Color(tier.Red, tier.Green, tier.Blue));
		preview.AddChild(slot);
		source.SetDragPreview(preview);
		return core.Id;
	}

	private static Polygon2D CreateDropTargetBackground(Vector2 position, float size) =>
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
}
