using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class GrantContractLeadRewardEffect(
	Contract lead,
	LeadContractState state) : IEffect<StarMap, ActorRuntime>
{
	private readonly ActivateContractEffect _activation = new(state);

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (!world.ContractRegistry.TryAdd(lead))
			throw new InvalidOperationException($"Unable to register lead reward '{lead.Id}'.");

		var records = _activation.Apply(world, runtime, actorId);
		if (!world.ContractRegistry.TryGetState(lead.Id, out var activated)
			|| activated.Status != EContractStatus.Active)
			throw new InvalidOperationException($"Unable to activate lead reward '{lead.Id}'.");
		return records;
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId)
	{
		_activation.Undo(world, runtime, actorId);
		world.ContractRegistry.Remove(lead.Id);
	}
}
