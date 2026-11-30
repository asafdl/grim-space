using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Core;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Presentation;

[BattleTestSuite]
public sealed class BattleItemDropReplayLinkerTests
{
	[Fact]
	public void Associate_PairsDropsWithTheirOwnPriorLethalImpact()
	{
		var history = new ITimelineEntry[]
		{
			Impact("enemy-a", hullBefore: 20, hullDamage: 5),
			Impact("enemy-a", hullBefore: 15, hullDamage: 15),
			Impact("enemy-b", hullBefore: 8, hullDamage: 8),
			Drop("enemy-b"),
			Drop("enemy-a"),
		};

		var associations = BattleItemDropReplayLinker.Associate(history);

		Assert.Equal("enemy-a", Assert.Single(associations[1]).TargetId);
		Assert.Equal("enemy-b", Assert.Single(associations[2]).TargetId);
		Assert.Equal(2, associations.Count);
	}

	[Fact]
	public void Associate_IgnoresDropsWithoutALeathalImpact()
	{
		var history = new ITimelineEntry[]
		{
			Impact("enemy-a", hullBefore: 10, hullDamage: 9),
			Drop("enemy-a"),
			Drop("enemy-b"),
		};

		Assert.Empty(BattleItemDropReplayLinker.Associate(history));
	}

	private static Record<ImpactFacts> Impact(string targetId, int hullBefore, int hullDamage) =>
		new(new ImpactFacts(
			"player",
			targetId,
			default,
			default,
			0,
			hullDamage,
			0,
			hullBefore));

	private static Record<BattleItemDropFact> Drop(string targetId) =>
		new(new BattleItemDropFact(
			targetId,
			new CoreItem(
				$"drop-{targetId}",
				ECoreKind.Shield,
				1,
				[new CoreModifier(ECoreModifierKind.ShieldPercent, 10)]),
			Coord.Zero,
			UsedTutorialGuarantee: false));
}
