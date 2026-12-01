using GrimSpace.Battle;
using GrimSpace.Battle.ActivationRound;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class ActionLogTests
{
	[Fact]
	public void AggregatesConsecutiveMoveSteps()
	{
		ITimelineEntry[] history =
		[
			new MoveStepAction("repurposed-miner-a"),
			new MoveStepAction("repurposed-miner-a"),
			new MoveStepAction("repurposed-miner-a"),
		];

		var lines = ActionLog.Format(history, id => $"enemy {id}");

		AssertEntries(lines, "Move · 3 steps|enemy repurposed-miner-a|fwd 3");
	}

	[Fact]
	public void AggregatesStepsAcrossTheirOwnMoveAndHeatRecords()
	{
		ITimelineEntry[] history =
		[
			new MoveStepAction("fighter-a"),
			new Record<MovedFacts>(new("fighter-a", Coord.Zero, Coord.Forward)),
			new MoveStepAction("fighter-a", ESpatialOrientation.Dorsal),
			new Record<MovedFacts>(new("fighter-a", Coord.Forward, Coord.Forward + Coord.Up)),
			new Record<HeatChangedFacts>(new("fighter-a", 10, false, false)),
			new MoveStepAction("fighter-a", ESpatialOrientation.Ventral),
			new Record<MovedFacts>(new("fighter-a", Coord.Forward + Coord.Up, Coord.Forward)),
			new MoveStepAction("fighter-a"),
			new Record<MovedFacts>(new("fighter-a", Coord.Forward, Coord.Forward * 2)),
			new MoveStepAction("fighter-a"),
			new Record<MovedFacts>(new("fighter-b", Coord.Zero, Coord.Forward)),
			new MoveStepAction("fighter-a"),
		];

		var lines = ActionLog.Format(history, id => id);

		AssertEntries(
			lines,
			"Move · 5 steps|fighter-a|fwd → up → down → fwd 2",
			"Move · 1 step|fighter-a|fwd");
	}

	[Fact]
	public void AggregatesCombinedManeuverSteps()
	{
		ITimelineEntry[] history =
		[
			new HeadingTurnAction("repurposed-miner-a", GrimSpace.Units.Maneuvering.EHeadingTurn.YawRight),
			new MoveStepAction("repurposed-miner-a"),
			new RollAction("repurposed-miner-a", GrimSpace.Units.Maneuvering.ERollDirection.Clockwise),
			new MoveStepAction("repurposed-miner-a"),
		];

		var lines = ActionLog.Format(history, id => $"enemy {id}");

		AssertEntries(lines, "Move · 2 steps|enemy repurposed-miner-a|yaw R → fwd → roll CW → fwd");
	}

	[Fact]
	public void AggregatesRotationOnlyActionsAsManeuver()
	{
		ITimelineEntry[] history =
		[
			new HeadingTurnAction("fighter-a", GrimSpace.Units.Maneuvering.EHeadingTurn.YawRight),
			new RollAction("fighter-a", GrimSpace.Units.Maneuvering.ERollDirection.Clockwise),
		];

		var lines = ActionLog.Format(history, id => id);

		AssertEntries(lines, "Maneuver|fighter-a|yaw R → roll CW");
	}

	[Fact]
	public void FormatsLightningCannonHit()
	{
		ITimelineEntry[] history =
		[
			new LightningCannonAction("repurposed-miner-a"),
			new Record<AreaDamageFacts>(new AreaDamageFacts(
				SourceId: "repurposed-miner-a",
				Cause: EImpactCause.LightningCannonBurst,
				Origin: Coord.Zero,
				Cells: new HashSet<Coord> { Coord.Forward })),
			new Record<ImpactFacts>(new ImpactFacts(
				SourceId: "repurposed-miner-a",
				TargetId: "fighter-b",
				Cause: EImpactCause.LightningCannonBurst,
				Face: ESpatialOrientation.Dorsal,
				ShieldDamage: 2,
				HullDamage: 1,
				ShieldBefore: 2,
				HullBefore: 10)),
		];

		var lines = ActionLog.Format(history, id => id switch
		{
			"repurposed-miner-a" => "enemy repurposed-miner-a",
			"fighter-b" => "player fighter-b",
			_ => id,
		});

		AssertEntries(
			lines,
			"Lightning Cannon · Hit|enemy repurposed-miner-a → player fighter-b|dorsal · 2 shield · 1 hull");
	}

	[Fact]
	public void FormatsScrapDroneSwarmMiss()
	{
		ITimelineEntry[] history = [new ScrapDroneSwarmAction("fighter-a", ESpatialOrientation.Port)];

		var lines = ActionLog.Format(history, id => $"player {id}");

		AssertEntries(
			lines,
			"Scrap Drone Swarm · Miss|player fighter-a|port mount");
	}

	[Fact]
	public void FormatsStingMiss()
	{
		ITimelineEntry[] history = [new StingAction("buzz", ESpatialOrientation.Retro)];

		var lines = ActionLog.Format(history, id => id);

		AssertEntries(lines, "Sting · Miss|buzz|retro mount");
	}

	[Fact]
	public void FormatsGoopGunBetweenMoves()
	{
		ITimelineEntry[] history =
		[
			new MoveStepAction("gooper"),
			new GoopGunAction("gooper", ESpatialOrientation.Forward, "goop-1"),
			new Record<MovedFacts>(new("gooper", Coord.Forward, Coord.Zero)),
			new MoveStepAction("gooper", ESpatialOrientation.Dorsal),
		];

		var lines = ActionLog.Format(history, id => id);

		AssertEntries(
			lines,
			"Move · 1 step|gooper|fwd",
			"Goop Gun|gooper|forward mount",
			"Move · 1 step|gooper|up");
	}

	[Fact]
	public void SkipsSystemNoise()
	{
		ITimelineEntry[] history =
		[
			new ProcessActivationRoundAction("repurposed-miner-a", EUnitActivationPhase.End),
			new TurnUpkeepAction("repurposed-miner-a"),
			new FuelBurnAction("repurposed-miner-a"),
			new Record<SpawnFacts>(new SpawnFacts(
				"repurposed-miner-a",
				"torpedo-x",
				EType.VoidBomb,
				State.FromShipInstance(ShipInstance.FromCatalog("torpedo-x", EType.VoidBomb), Coord.Zero))),
		];

		Assert.Empty(ActionLog.Format(history, id => id));
	}

	[Fact]
	public void PreservesActionOrderWithoutSpacerEntries()
	{
		ITimelineEntry[] history =
		[
			new MoveStepAction("fighter-a"),
			new Record<UnitActivationRoundPhase>(
				new UnitActivationRoundPhase("fighter-a", EUnitActivationPhase.End)),
			new MoveStepAction("repurposed-miner-b"),
			new MoveStepAction("repurposed-miner-b"),
		];

		var lines = ActionLog.Format(history, id => id);

		AssertEntries(
			lines,
			"Move · 1 step|fighter-a|fwd",
			"Move · 2 steps|repurposed-miner-b|fwd 2");
	}

	[Fact]
	public void CombinedOrientationChangesRemainInMoveSummary()
	{
		ITimelineEntry[] history =
		[
			new MoveStepAction("fighter-a"),
			new HeadingTurnAction("fighter-a", GrimSpace.Units.Maneuvering.EHeadingTurn.YawRight),
			new MoveStepAction("fighter-a"),
			new RollAction("fighter-a", GrimSpace.Units.Maneuvering.ERollDirection.Clockwise),
			new MoveStepAction("fighter-a"),
			new MoveStepAction("fighter-a"),
		];

		var lines = ActionLog.Format(history, id => id);

		AssertEntries(lines, "Move · 4 steps|fighter-a|fwd → yaw R → fwd → roll CW → fwd 2");
	}

	[Fact]
	public void ImpactBreaksMoveSummary()
	{
		ITimelineEntry[] history =
		[
			new MoveStepAction("fighter-a"),
			new MoveStepAction("fighter-a"),
			new Record<ImpactFacts>(new ImpactFacts(
				SourceId: "hazard",
				TargetId: "fighter-a",
				Cause: EImpactCause.ScrapDroneSwarmBurst,
				Face: ESpatialOrientation.Forward,
				ShieldDamage: 1,
				HullDamage: 0,
				ShieldBefore: 1,
				HullBefore: 10)),
			new MoveStepAction("fighter-a"),
		];

		var lines = ActionLog.Format(history, id => id);

		AssertEntries(
			lines,
			"Move · 2 steps|fighter-a|fwd 2",
			"Impact · Scrap Drone Swarm|hazard → fighter-a|forward · 1 shield",
			"Move · 1 step|fighter-a|fwd");
	}

	private static void AssertEntries(
		IReadOnlyList<ActionLog.Entry> entries,
		params string[] expected) =>
		Assert.Equal(
			expected,
			entries.Select(entry => string.Join('|', entry.Metadata.Prepend(entry.Title))));
}
