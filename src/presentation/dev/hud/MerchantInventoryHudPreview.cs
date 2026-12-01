using Godot;
using GrimSpace.Application;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Presentation.Ui;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class MerchantInventoryHudPreview : Control
{
	private const string TransactionSfxPath = "res://assets/sfx/ui/resource_transaction.wav";

	private UiHudDevContext _context = null!;
	private CoreMerchantHudOverlay _merchant = null!;
	private AudioStreamPlayer _transactionSfx = null!;

	public override void _Ready()
	{
		_context = UiHudDevContext.CreateInventoryPreview();
		var contractId = _context.PrepareCoreSalePreview();
		_merchant = new CoreMerchantHudOverlay();
		AddChild(_merchant);
		_transactionSfx = new AudioStreamPlayer
		{
			Stream = GD.Load<AudioStream>(TransactionSfxPath)
				?? throw new InvalidOperationException($"Could not load SFX '{TransactionSfxPath}'."),
			Bus = AudioBuses.Sfx,
		};
		AddChild(_transactionSfx);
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
			else
				_transactionSfx.Play();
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
