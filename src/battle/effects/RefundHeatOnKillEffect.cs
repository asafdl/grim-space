using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Battle.Effects;

public sealed class RefundHeatOnKillEffect(string unitId, AbilityMount mount)
	: IEffect<BattleWorld, ActorRuntime>
{
	private HeatChangeEffect? _heat;
	private bool _applied;

	public IReadOnlyList<IRecord> Apply(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		var actor = world.StateOf(unitId);
		if (actor.Overheat)
			return [];

		var counters = actor.MountRuntimeFor(mount);
		var amount = counters.PendingHeatRefund;
		if (amount <= 0)
			return [];

		_heat = new HeatChangeEffect(amount, EHeatChangeReason.KillRefund, mount, pendingHeatRefund: 0);
		var records = _heat.Apply(world, runtime, unitId);
		_applied = true;
		return records;
	}

	public void Undo(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		if (!_applied)
			return;

		_heat?.Undo(world, runtime, unitId);
		_applied = false;
	}
}
