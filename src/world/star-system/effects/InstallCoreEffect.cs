using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class InstallCoreEffect(string coreId, string shipId, CoreSlot slot, string? expectedCoreId)
	: IEffect<StarMap, ActorRuntime>
{
	private IReadOnlyList<InventorySnapshotEntry>? _before;

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		var inventory = world.ItemInventory
			?? throw new InvalidOperationException("Core installation requires run inventory.");
		_before = inventory.CaptureSnapshot();
		if (expectedCoreId is null)
			inventory.EquipCore(coreId, shipId, slot);
		else
			inventory.ReplaceCore(coreId, shipId, slot, expectedCoreId);
		return [];
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (_before is null || world.ItemInventory is not { } inventory)
			throw new InvalidOperationException("Core installation has not been applied.");
		inventory.RestoreSnapshot(_before);
		_before = null;
	}
}
