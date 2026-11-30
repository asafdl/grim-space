using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;

namespace GrimSpace.Battle.Effects;

public sealed class RecordBattleItemDropEffect(BattleItemDropFact drop)
	: IEffect<BattleWorld, ActorRuntime>
{
	private bool _applied;

	public IReadOnlyList<IRecord> Apply(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		world.AddPendingItemDrop(drop);
		_applied = true;
		return [new Record<BattleItemDropFact>(drop)];
	}

	public void Undo(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		if (!_applied)
			return;

		world.RemovePendingItemDrop(drop.TargetId);
		_applied = false;
	}
}
