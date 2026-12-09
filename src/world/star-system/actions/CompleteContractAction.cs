using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.Factions;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record CompleteContractAction(
	string ActorId,
	string ContractId,
	EFaction IssuerFaction,
	ResourceBundle Payment) : IAction<StarMap, ActorRuntime>
{
	private static readonly string[] ContractRewardTags =
	[StarMapActionTags.Reward, StarMapActionTags.Contract];

	private static readonly string[] OptimalityContractRewardTags =
	[StarMapActionTags.Reward, StarMapActionTags.Contract, StarMapActionTags.TheOptimality];

	IReadOnlyList<string> IAction.Tags =>
		IssuerFaction == EFaction.TheOptimality
			? OptimalityContractRewardTags
			: ContractRewardTags;

	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		CompleteContractDef.Instance;
}

public sealed class CompleteContractDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	public static CompleteContractDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];

	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime) =>
		action is CompleteContractAction complete
		&& world.ContractRegistry.TryGet(complete.ContractId, out var contract)
		&& world.ContractRegistry.TryGetState(complete.ContractId, out var state)
		&& state.Status == EContractStatus.Active
		&& state.HolderUnitId == complete.ActorId
		&& contract.IssuerFaction == complete.IssuerFaction
		&& PaymentMatches(contract.Terms.Payment, complete.Payment)
		&& state.IsObjectiveMet();

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(
		IAction action,
		StarMap world,
		ActorRuntime runtime)
	{
		var complete = (CompleteContractAction)action;
		if (!IsLegal(complete, world, runtime))
			return [];

		if (!world.ContractRegistry.TryGet(complete.ContractId, out var contract))
			throw new InvalidOperationException($"Contract '{complete.ContractId}' disappeared during completion.");
		Contract? lead = null;
		LeadContractState? leadState = null;
		if (contract.Terms.LeadReward is not null
			&& !LeadContractActivation.TryBuildRewardLead(
				world, contract, complete.ActorId, world.Timeline.Clock.Current,
				out lead, out leadState))
		{
			throw new InvalidOperationException(
				$"Unable to create the promised lead reward for contract '{contract.Id}'.");
		}

		var effects = new List<IEffect<StarMap, ActorRuntime>>
		{
			new EndContractEffect(complete.ContractId, EContractStatus.Completed),
		};
		if (!complete.Payment.IsEmpty)
			effects.Add(new ChangeResourceEffect(TransactionSource.ContractPayment, complete.Payment));
		if (lead is not null && leadState is not null)
		{
			effects.Add(new GrantContractLeadRewardEffect(lead, leadState));
			effects.Add(new ScheduleLeadSaleTimelineEffect(
				lead.Id, world.Timeline.Clock.Current, leadState.DeadlineTick));
		}

		return effects;
	}

	private static bool PaymentMatches(ResourceBundle expected, ResourceBundle actual)
	{
		if (expected.IsEmpty)
			return actual.IsEmpty;

		foreach (var (id, amount) in expected)
		{
			if (!actual.TryGet(id, out var actualAmount) || actualAmount != amount)
				return false;
		}

		foreach (var (id, _) in actual)
		{
			if (!expected.TryGet(id, out _))
				return false;
		}

		return true;
	}
}
