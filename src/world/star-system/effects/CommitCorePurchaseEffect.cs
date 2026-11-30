using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class CommitCorePurchaseEffect(string contractId, CoreMerchantStock.Offering offer)
	: IEffect<StarMap, ActorRuntime>
{
	private LeadContractState? _previous;

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (world.ItemInventory is not { } inventory
			|| inventory.TryGetItem(offer.Item.Id, out _)
			|| !world.ContractRegistry.TryGetState(contractId, out var state)
			|| state is not LeadContractState lead)
			throw new InvalidOperationException("Core purchase cannot be applied to the current world.");

		var next = lead.MarkCoreSlotPurchased(offer.Slot);
		inventory.Register(offer.Item.Clone(), actorId);
		_previous = lead;
		world.ContractRegistry.ReplaceState(next);
		return [new Record<CorePurchaseCommitted>(
			new CorePurchaseCommitted(contractId, offer.Slot, offer.Item, offer.Cost))];
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (_previous is null || world.ItemInventory is not { } inventory)
			throw new InvalidOperationException("Core purchase cannot be undone before it is applied.");

		inventory.Remove(offer.Item.Id);
		world.ContractRegistry.ReplaceState(_previous);
		_previous = null;
	}
}
