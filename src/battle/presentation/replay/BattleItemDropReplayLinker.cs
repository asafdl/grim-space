using GrimSpace.Battle.Effects;
using GrimSpace.Core;
using GrimSpace.Core.Actions;

namespace GrimSpace.Battle.Presentation.Replay;

internal static class BattleItemDropReplayLinker
{
	internal static IReadOnlyDictionary<int, IReadOnlyList<BattleItemDropFact>> Associate(
		IReadOnlyList<ITimelineEntry> history)
	{
		ArgumentNullException.ThrowIfNull(history);
		var lethalImpactsByTarget = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
		var dropsByImpactIndex = new Dictionary<int, List<BattleItemDropFact>>();

		for (var index = 0; index < history.Count; index++)
		{
			switch (history[index])
			{
				case Record<ImpactFacts> { Value: { IsLethal: true } impact }:
					if (!lethalImpactsByTarget.TryGetValue(impact.TargetId, out var indexes))
						lethalImpactsByTarget.Add(impact.TargetId, indexes = new Queue<int>());
					indexes.Enqueue(index);
					break;
				case Record<BattleItemDropFact> { Value: var drop }:
					if (!lethalImpactsByTarget.TryGetValue(drop.TargetId, out var candidates)
						|| candidates.Count == 0)
						break;

					var impactIndex = candidates.Dequeue();
					if (candidates.Count == 0)
						lethalImpactsByTarget.Remove(drop.TargetId);
					if (!dropsByImpactIndex.TryGetValue(impactIndex, out var drops))
						dropsByImpactIndex.Add(impactIndex, drops = []);
					drops.Add(drop);
					break;
			}
		}

		return dropsByImpactIndex.ToDictionary(
			pair => pair.Key,
			pair => (IReadOnlyList<BattleItemDropFact>)Array.AsReadOnly(pair.Value.ToArray()));
	}
}
