using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Battle.Effects;

public sealed class SpendHeatEffect(AbilityMount mount) : IEffect<BattleWorld, ActorRuntime>
{
	private HeatChangeEffect? _heat;
	private bool _applied;

	public IReadOnlyList<IRecord> Apply(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		var actor = world.StateOf(actorId);
		var installed = actor.FindInstalled(mount.Kind, mount.Facet)
			?? throw new InvalidOperationException($"Ability '{mount.Kind}' is not installed on '{mount.Facet}'.");
		var cost = installed.Spec.HeatCost;
		if (cost <= 0)
			throw new InvalidOperationException($"Ability '{mount.Kind}' has no heat cost to spend.");
		if (actor.Heat < cost)
			throw new InvalidOperationException(
				$"Actor '{actorId}' cannot spend {cost} heat with only {actor.Heat} available.");

		_heat = new HeatChangeEffect(
			-cost,
			EHeatChangeReason.Spend,
			mount,
			installed.Spec.RefundsHeatOnKill ? cost : null);
		var records = _heat.Apply(world, runtime, actorId);
		_applied = true;
		return records;
	}

	public void Undo(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		if (!_applied)
			return;

		_heat?.Undo(world, runtime, actorId);
		_applied = false;
	}
}
