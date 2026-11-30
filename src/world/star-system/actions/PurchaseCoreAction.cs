using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record PurchaseCoreAction(
	string ActorId, LeadSaleMerchantEndpoint Endpoint, int Slot, string ExpectedCoreId)
	: IAction<StarMap, ActorRuntime>
{
	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		PurchaseCoreActionDef.Instance;
}

public sealed class PurchaseCoreActionDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	public static PurchaseCoreActionDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];

	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime)
	{
		if (action is not PurchaseCoreAction purchase
			|| purchase.ActorId != GrimSpace.Run.State.PlayerFleetUnitId
			|| purchase.Endpoint is null
			|| string.IsNullOrWhiteSpace(purchase.Endpoint.ContractId)
			|| string.IsNullOrWhiteSpace(purchase.ExpectedCoreId)
			|| world.ItemInventory is not { } inventory
			|| inventory.StashCoresOwnedBy(purchase.ActorId).Count >= GrimSpace.Run.Items.Inventory.MaxStashCores
			|| inventory.TryGetItem(purchase.ExpectedCoreId, out _)
			|| !world.FleetRegistry.TryGet(purchase.ActorId, out var fleet)
			|| fleet.State.CurrentEngagement?.Phase == EEngagementPhase.Engaged
			|| !world.ContractRegistry.TryGetState(purchase.Endpoint.ContractId, out var state)
			|| state is not LeadContractState { HolderUnitId: var holder }
			|| holder != purchase.ActorId)
			return false;

		var offer = FindOffer(purchase, world);
		return offer is not null && world.PlayerResources.CanApply(offer.Cost.Negate());
	}

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(
		IAction action, StarMap world, ActorRuntime runtime)
	{
		if (action is not PurchaseCoreAction purchase || !IsLegal(action, world, runtime))
			throw new InvalidOperationException("Core purchase cannot be resolved against the current world.");
		var offer = FindOffer(purchase, world)
			?? throw new InvalidOperationException("The selected core offering is no longer available.");

		return
		[
			new ChangeResourceEffect(TransactionSource.MerchantPurchase, offer.Cost.Negate()),
			new CommitCorePurchaseEffect(purchase.Endpoint.ContractId, offer),
		];
	}

	private static CoreMerchantStock.Offering? FindOffer(PurchaseCoreAction purchase, StarMap world) =>
		CoreMerchantStock.AvailableFor(world, purchase.Endpoint)
			.FirstOrDefault(offer => offer.Slot == purchase.Slot && offer.Item.Id == purchase.ExpectedCoreId);
}
