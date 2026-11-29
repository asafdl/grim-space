using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Core.Ids;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record HirePilotAction(
	string ActorId,
	LeadSaleMerchantEndpoint Endpoint,
	int Slot) : IAction<StarMap, ActorRuntime>
{
	public string PilotId { get; init; } = TypedIdGenerator.NextId("pilot");
	public string ShipId { get; init; } = TypedIdGenerator.NextId("ship");

	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		HirePilotActionDef.Instance;
}

public sealed class HirePilotActionDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	public static HirePilotActionDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];

	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime)
	{
		if (action is not HirePilotAction hire)
			return false;
		if (!TryResolveHire(hire, world, out var contractId, out var candidate, out var cost))
			return false;
		if (!MerchantPurchaseValidation.EndpointServesMerchantSubtype(
				world,
				hire.Endpoint,
				EMerchantSubtype.Pilots))
			return false;
		if (!world.FleetRegistry.TryGet(hire.ActorId, out var fleet))
			return false;
		if (fleet.State.CurrentEngagement?.Phase == EEngagementPhase.Engaged)
			return false;
		if (!PilotHireCommittedEffect.CanApply(world, hire.ActorId, hire.PilotId, hire.ShipId, candidate.Profile))
			return false;

		return world.PlayerResources.CanApply(cost.Negate());
	}

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(
		IAction action,
		StarMap world,
		ActorRuntime runtime)
	{
		if (action is not HirePilotAction hire)
			return [];
		if (!TryResolveHire(hire, world, out var contractId, out var candidate, out var cost))
			return [];

		var committed = new PilotHireCommitted(candidate.Profile);

		return
		[
			new ChangeResourceEffect(TransactionSource.MerchantPurchase, cost.Negate()),
			new MarkLeadPilotHireSlotPurchasedEffect(contractId, hire.Slot),
			new PilotHireCommittedEffect(committed, hire.PilotId, hire.ShipId),
		];
	}

	internal static bool TryResolveHire(
		HirePilotAction hire,
		StarMap world,
		out string contractId,
		out PilotRecruitment.PilotHireCandidate candidate,
		out ResourceBundle cost)
	{
		contractId = hire.Endpoint.ContractId;
		candidate = null!;
		cost = ResourceBundle.Empty;
		if (string.IsNullOrWhiteSpace(contractId))
			return false;
		if (!world.ContractRegistry.TryGetState(contractId, out var state)
			|| state is not LeadContractState lead)
			return false;
		if (lead.PurchasedPilotHireSlots.Contains(hire.Slot))
			return false;
		if (!PilotRecruitment.TryGetHireCandidate(world, contractId, hire.Slot, out candidate))
			return false;

		cost = PilotRecruitment.Price(world, candidate);
		return true;
	}
}
