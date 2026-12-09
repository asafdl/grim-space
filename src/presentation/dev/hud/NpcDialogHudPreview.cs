using Godot;
using GrimSpace.World.StarSystem.Poi.Dialog;
using GrimSpace.World.StarSystem.Presentation.Facilities;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class NpcDialogHudPreview : Control
{
	public override void _Ready()
	{
		UiHudPreviewChrome.Attach(
			this,
			"NPC dialog HUD preview",
			"Delivery conversation");

		var overlay = new NpcDialogHudOverlay();
		AddChild(overlay);
		overlay.Open(FacilityNpcDialogs.DeliveryTurnIn(
			"Operator",
			"Leave the cargo here. Payment is already on its way.",
			isFinal: true));
	}
}
