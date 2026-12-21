using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Engine;
using GrimSpace.Units.Enums;

namespace GrimSpace.Battle.Reinforcements;

internal sealed class ReinforcementExecutionAgent(BattleWorld world) : ExecutionAgent<BattleWorld, ActorRuntime>
{
	protected override bool PublishOnActivate => false;

	public void PlanAndPublish()
	{
		var pending = world.PendingReinforcements;
		if (!CanPublish || pending.IsEmpty)
			return;

		var turn = world.Timeline.Clock.Current;
		var batch = pending.TakeWhile(entry => entry.Wave.DueTurn <= turn)
			.Select(entry => new SpawnReinforcementWaveAction(entry.Wave.Id))
			.ToList();

		if (batch.Count == 0 && !world.UnitRegistry.All.Any(unit => unit.Team == ETeam.Enemy && unit.State.IsAlive))
			batch.Add(new SpawnReinforcementWaveAction(pending[0].Wave.Id));

		if (batch.Count != 0)
			Publish(batch);
	}
}
