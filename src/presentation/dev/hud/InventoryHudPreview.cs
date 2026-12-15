using Godot;
using GrimSpace.Pilots;
using GrimSpace.Run;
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
		var args = OS.GetCmdlineUserArgs();
		var preview = args.Contains("--skill-preview");
		var identity = args.Contains("--identity-preview");
		var pilot = _context.Run.PilotRegistry.All.First();
		if (identity)
			_inventory.GetNode<PilotCharacterSheetOverlay>("PilotSheet").IdentityRowPreview = p =>
				PilotIdentityIconRail.Build(p.BackgroundId, p.ClassId,
					[EPilotQuirkId.Charismatic], [EPilotQuirkId.NeuroDrugAddict]);
		if (preview)
		{
			_context.Run.PilotRegistry.Update(PilotProgression.AddExperience(pilot, PilotProgression.ExperienceForLevel(3)));
			if (!_context.Run.TryLearnPilotSkill(pilot.Id, EPilotSkillId.ReinforcedHull))
				throw new InvalidOperationException("Could not prepare the learned skill preview.");
		}
		_inventory.Open(_context.Run, pilot.Id, showInventory: !preview && !identity && !args.Contains("--character-sheet"));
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
