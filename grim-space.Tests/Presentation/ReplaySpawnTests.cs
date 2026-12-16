using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Units;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Presentation;

[BattleTestSuite]
public sealed class ReplaySpawnTests
{
	[Fact]
	public void ActionLog_FormatsRepurposedMinerDeploy()
	{
		ITimelineEntry[] history =
		[
			new SpawnRepurposedMinerAction("carrier-a", ESpatialOrientation.Ventral, "repurposed-miner-b"),
			new Record<SpawnFacts>(new SpawnFacts(
				"carrier-a",
				"repurposed-miner-b",
				EType.RepurposedMiner,
				State.FromShipInstance(ShipInstance.FromCatalog("repurposed-miner-b", EType.RepurposedMiner), Coord.Zero))),
		];

		var lines = ActionLog.Format(history, id => id switch
		{
			"carrier-a" => "enemy carrier-a",
			"repurposed-miner-b" => "enemy repurposed-miner-b",
			_ => id,
		});

		AssertEntry(lines, "enemy carrier-a", "enemy repurposed-miner-b");
	}

	[Fact]
	public void ActionLog_UsesSpawnedUnitIdWhenPresent()
	{
		ITimelineEntry[] history =
			[new SpawnRepurposedMinerAction("carrier-a", ESpatialOrientation.Ventral, "repurposed-miner-b")];

		var lines = ActionLog.Format(history, id => $"enemy {id}");

		AssertEntry(lines, "enemy carrier-a", "enemy repurposed-miner-b");
	}

	[Fact]
	public void ActionLog_KeepsMultiHitImpactsAndOneKillRefund()
	{
		var mount = new AbilityMount(EAbilityKind.RoadsWeDontNeedRoads, ESpatialOrientation.Forward);
		ITimelineEntry[] history =
		[
			new HighVelocityRodAction("rogue", ESpatialOrientation.Ventral),
			new Record<HeatChangedFacts>(new("rogue", 20, false, false, EHeatChangeReason.None)),
			new Record<ImpactFacts>(new(
				"rogue", "enemy-a", EImpactCause.HighVelocityRod, ESpatialOrientation.Forward,
				0, 5, 0, 5)),
			new Record<HeatChangedFacts>(new(
				"rogue", 90, false, false, EHeatChangeReason.KillRefund, mount, Delta: 70, PendingHeatRefund: 0)),
			new Record<ImpactFacts>(new(
				"rogue", "enemy-b", EImpactCause.HighVelocityRod, ESpatialOrientation.Forward,
				2, 1, 2, 8)),
		];

		var lines = ActionLog.Format(history, id => id);

		Assert.Equal(3, lines.Count);
		Assert.Equal(1, lines.Count(entry => entry.Metadata.Any(meta => meta.Contains("70", StringComparison.Ordinal))));
	}

	private static void AssertEntry(IReadOnlyList<ActionLog.Entry> entries, params string[] fragments)
	{
		var metadata = string.Join('\n', Assert.Single(entries).Metadata);
		foreach (var fragment in fragments)
			Assert.Contains(fragment, metadata);
	}
}
