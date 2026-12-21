using System.Collections.Immutable;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;

namespace GrimSpace.Battle.Effects;

public readonly record struct ReinforcementWaveArrived(int WaveId, ImmutableArray<string> ShipIds);

internal sealed class SpawnReinforcementWaveEffect(
	PendingReinforcementWave pending, Unit[] units) : IEffect<BattleWorld, ActorRuntime>
{
	public IReadOnlyList<IRecord> Apply(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		for (var i = 0; i < units.Length; i++)
		{
			var unit = units[i];
			world.UnitRegistry.Add(unit);
			BattleStatusMaterializer.Materialize(world, unit.State.Id, ActorRuntime.From(pending.Spawns[i].Pilot));
		}

		world.PendingReinforcements = world.PendingReinforcements.RemoveAt(0);
		return [new Record<ReinforcementWaveArrived>(new(pending.Wave.Id, [.. units.Select(unit => unit.State.Id)]))];
	}

	public void Undo(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		foreach (var unit in units)
		{
			world.ActivationRoundLists.RemoveAllMatching(unit.State.Id, _ => true);
			world.UnitRegistry.Remove(unit.State.Id);
		}
		world.PendingReinforcements = world.PendingReinforcements.Insert(0, pending);
	}
}
