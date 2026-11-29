using Godot;
using GrimSpace.World.StarSystem.Presentation.Facilities;

namespace GrimSpace.Presentation.Dev.Hud;

/// <summary>Black-market pilot hiring preview.</summary>
public sealed partial class BlackMarketSaleHudPreview : Control
{
	public override void _Ready()
	{
		var dev = UiHudDevContext.Create();
		var setup = dev.PreparePilotHirePreview();
		var pilotContractId = setup.ContractId;

		UiHudPreviewChrome.Attach(
			this,
			"Black market sale HUD preview",
			"Hire pilots with baseline ships");

		var hud = new BlackMarketSaleHudOverlay();
		UiHudPreviewChrome.MountOverlay(this, hud);
		hud.Open(dev.Run, "", pilotContractId);

		void Sync()
		{
			dev.StarSystem.RefreshPlayerAgent();
			hud.Sync(dev.Run, pilotContractId);
		}

		hud.HireRequested += slot =>
		{
			if (!dev.Intents.TryHirePilot(setup.Endpoint, slot))
				GD.PushWarning($"Pilot hire rejected for slot {slot}.");
			Sync();
		};
	}
}
