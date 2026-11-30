using Godot;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Presentation.Ui;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class MerchantInventoryHudPreview : Control
{
	private UiHudDevContext _context = null!;
	private CoreMerchantHudOverlay _merchant = null!;

	public override void _Ready()
	{
		_context = UiHudDevContext.CreateInventoryPreview();
		var contractId = _context.PrepareCoreSalePreview();
		_merchant = new CoreMerchantHudOverlay();
		AddChild(_merchant);
		var commands = new CoreInventoryCommands(_context.Run, _context.Intents, Sync,
			(summary, details) => GD.PushError($"{summary} {details}"));
		_merchant.InstallRequested += commands.TryInstall;
		_merchant.ScrapRequested += commands.TryScrap;
		_merchant.SkillLearnRequested += commands.LearnSkill;
		_merchant.IdentityEdited += commands.EditIdentity;
		_merchant.PaletteRandomizeRequested += commands.RandomizePalette;
		_merchant.DismissRequested += commands.DismissPilot;
		_merchant.PurchaseRequested += offer =>
		{
			if (!_context.Intents.TryPurchaseCore(
					new GrimSpace.World.StarSystem.Merchants.LeadSaleMerchantEndpoint(contractId),
					offer.Slot, offer.Item.Id))
				GD.PushError($"Purchase of '{offer.Item.Id}' was rejected.");
			Sync();
		};
		_context.StarSystem.WorldUpdated += Sync;
		_merchant.Open(_context.Run, "Core dealer (dev)", contractId);
	}

	private void Sync() => _merchant.Sync(_context.Run);

	public override void _ExitTree()
	{
		_context.StarSystem.WorldUpdated -= Sync;
		_context.Run.Dispose();
	}
}
