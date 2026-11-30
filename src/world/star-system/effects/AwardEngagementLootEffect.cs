using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class AwardEngagementLootEffect(
	IReadOnlyList<LootRoll> rolls,
	ResourceBundle total,
	string? battleId = null) : IEffect<StarMap, ActorRuntime>
{
	private readonly ChangeResourceEffect _resources =
		new(TransactionSource.BattleLoot, total);

	public IReadOnlyList<LootRoll> Rolls { get; } = rolls;

	public ResourceBundle Total { get; } = total;

	public AwardEngagementLootEffect WithLoot(
		IReadOnlyList<LootRoll> replacementRolls,
		ResourceBundle replacementTotal)
	{
		ArgumentNullException.ThrowIfNull(replacementRolls);
		ArgumentNullException.ThrowIfNull(replacementTotal);
		return new AwardEngagementLootEffect(replacementRolls, replacementTotal, battleId);
	}

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		var records = _resources.Apply(world, runtime, actorId);
		if (records.Count == 0 || battleId is null)
			return records;
		return [.. records, new Record<BattleLootResourceAward>(new(battleId, Total))];
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId) =>
		_resources.Undo(world, runtime, actorId);
}
