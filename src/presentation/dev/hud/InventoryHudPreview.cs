using Godot;
using GrimSpace.World.StarSystem.Presentation.Ui;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class InventoryHudPreview : Control
{
	private UiHudDevContext _context = null!;
	private FleetInventoryHudOverlay _inventory = null!;

	public override void _Ready()
	{
		_context = UiHudDevContext.CreateInventoryPreview();
		_inventory = new FleetInventoryHudOverlay();
		AddChild(_inventory);
		var commands = new CoreInventoryCommands(_context.Run, _context.Intents, Sync,
			(summary, details) => GD.PushError($"{summary} {details}"));
		_inventory.InstallRequested += commands.TryInstall;
		_inventory.ScrapRequested += commands.TryScrap;
		_inventory.SkillLearnRequested += commands.LearnSkill;
		_inventory.IdentityEdited += commands.EditIdentity;
		_inventory.PaletteRandomizeRequested += commands.RandomizePalette;
		_inventory.DismissRequested += commands.DismissPilot;
		_context.StarSystem.WorldUpdated += Sync;
		_inventory.Open(_context.Run, _context.Run.PilotRegistry.All.First().Id, showInventory: true);
	}

	private void Sync()
	{
		if (_inventory.IsOpen)
			_inventory.Sync(_context.Run);
	}

	public override void _ExitTree()
	{
		_context.StarSystem.WorldUpdated -= Sync;
		_context.Run.Dispose();
	}
}
