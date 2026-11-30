using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Core.Actions;
using GrimSpace.Pilots;
using GrimSpace.Presentation.Dev.Hud;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Tests;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Tests.Presentation;

[IntegrationTestSuite]
public sealed class BattleVictorySummaryTests
{
	[Fact]
	public void LastPlayerDamagerByTarget_CreditsVoidBombKillToSpawner()
	{
		var timeline = new ITimelineEntry[]
		{
			new Record<SpawnFacts>(new SpawnFacts(
				"fighter-a",
				"void-bomb-1",
				EType.VoidBomb,
				default)),
			new Record<ImpactFacts>(new ImpactFacts("void-bomb-1", "enemy-1", default, default, 0, 20, 0, 20)),
		};
		var players = new HashSet<string>(StringComparer.Ordinal) { "fighter-a" };

		var killers = BattleKillAttribution.LastPlayerDamagerByTarget(timeline, players);

		Assert.Equal("fighter-a", killers["enemy-1"]);
	}

	[Fact]
	public void ForPlayerUnits_CreditsVoidBombDamageToSpawner()
	{
		var timeline = new ITimelineEntry[]
		{
			new Record<SpawnFacts>(new SpawnFacts(
				"fighter-a",
				"void-bomb-1",
				EType.VoidBomb,
				default)),
			new Record<ImpactFacts>(new ImpactFacts("void-bomb-1", "enemy-1", default, default, 5, 20, 5, 100)),
			new Record<ImpactFacts>(new ImpactFacts("enemy-1", "fighter-a", default, default, 0, 12, 0, 100)),
		};
		var players = new HashSet<string>(StringComparer.Ordinal) { "fighter-a" };

		var totals = BattleUnitPerformance.ForPlayerUnits(timeline, players)["fighter-a"];

		Assert.Equal(25, totals.Dealt);
		Assert.Equal(12, totals.Taken);
		Assert.Equal(0, totals.HealingDone);
	}

	[Fact]
	public void ForPlayerUnits_CreditsAllyHealingToHealer()
	{
		var timeline = new ITimelineEntry[]
		{
			new Record<HealFacts>(new HealFacts(
				"fighter-a",
				"fighter-b",
				default,
				default,
				10,
				5)),
		};
		var players = new HashSet<string>(StringComparer.Ordinal) { "fighter-a", "fighter-b" };

		var totals = BattleUnitPerformance.ForPlayerUnits(timeline, players);

		Assert.Equal(15, totals["fighter-a"].HealingDone);
		Assert.Equal(0, totals["fighter-b"].HealingDone);
	}

	[Fact]
	public void Build_ListsPilotsWithDamageXpAndScore()
	{
		var spawns = new[]
		{
			PlayerSpawn("fighter-a", "pilot-a"),
			PlayerSpawn("fighter-b", "pilot-b"),
			EnemySpawn("enemy-1"),
		};
		var outcome = WinOutcome(
			[
				OutcomeTestKit.Handoff("fighter-a", EType.Fighter, 1),
				OutcomeTestKit.Handoff("fighter-b", EType.Fighter, 1),
				OutcomeTestKit.Handoff("enemy-1", EType.Fighter, 0),
			],
			new Dictionary<string, int>(StringComparer.Ordinal)
			{
				["fighter-a"] = 100,
				["fighter-b"] = 0,
			});
		var timeline = new ITimelineEntry[]
		{
			new Record<ImpactFacts>(new ImpactFacts("fighter-a", "enemy-1", default, default, 0, 400, 0, 400)),
			new Record<ImpactFacts>(new ImpactFacts("enemy-1", "fighter-b", default, default, 0, 30, 0, 100)),
		};

		var summary = BattleVictorySummaryBuilder.Build(
			outcome,
			spawns,
			PilotProgression.DefaultXpDifficulty,
			timeline,
			_ => null);

		Assert.Equal(2, summary.Pilots.Count);
		var top = summary.Pilots[0];
		Assert.Equal("pilot-a", top.DisplayName);
		Assert.Equal(400, top.DamageDealt);
		Assert.Equal(0, top.DamageTaken);
		Assert.Equal(
			PilotProgression.ExperienceFromPerformance(
				PilotProgression.BattleXpBase(1, PilotProgression.DefaultXpDifficulty),
				100),
			top.ExperienceEarned);
		Assert.Equal(0, top.ExperiencePointsBefore);
		Assert.Equal(top.ExperienceEarned, top.ExperiencePointsAfter);
		Assert.Equal('A', top.ScoreGrade);
		Assert.False(top.IsScrapped);

		var second = summary.Pilots[1];
		Assert.Equal(0, second.DamageDealt);
		Assert.Equal(30, second.DamageTaken);
		Assert.Equal(
			PilotProgression.ExperienceFromPerformance(
				PilotProgression.BattleXpBase(1, PilotProgression.DefaultXpDifficulty),
				0),
			second.ExperienceEarned);
		Assert.True(second.ExperienceEarned > 0);
		Assert.False(second.IsScrapped);
	}

	[Fact]
	public void Build_TreatsRegistryXpAsPostGrantWhenAlreadyApplied()
	{
		var spawns = new[]
		{
			PlayerSpawn("fighter-a", "pilot-a"),
			EnemySpawn("enemy-1"),
		};
		var outcome = WinOutcome(
			[OutcomeTestKit.Handoff("fighter-a", EType.Fighter, 1)],
			new Dictionary<string, int>(StringComparer.Ordinal) { ["fighter-a"] = 80 });
		var battleBase = PilotProgression.BattleXpBase(1, PilotProgression.DefaultXpDifficulty);
		var xp = PilotProgression.ExperienceFromPerformance(battleBase, 80);
		// Avoid CreateForShip: CyberJunkie rolls apply +10% XP and desync grant vs seeded XP.
		var pilot = PilotProgression.AddExperience(
			Pilot.FromRecruitProfile(
				"fighter-a",
				new PilotRecruitProfile(
					"Test Pilot",
					"pilot_01",
					EPilotBackgroundId.ScrapDrone,
					classId: EOperatorClassId.SpaceRanger)),
			xp);

		var summary = BattleVictorySummaryBuilder.Build(
			outcome,
			spawns,
			PilotProgression.DefaultXpDifficulty,
			[],
			id => string.Equals(id, "pilot-a", StringComparison.Ordinal) ? pilot : null);

		var row = Assert.Single(summary.Pilots);
		Assert.Equal(xp, row.ExperienceEarned);
		Assert.Equal(0, row.ExperiencePointsBefore);
		Assert.Equal(xp, row.ExperiencePointsAfter);
	}

	[Fact]
	public void Build_LoseIncludesPilotRowsAndMarksScrappedHull()
	{
		var spawns = new[]
		{
			PlayerSpawn("fighter-a", "pilot-a"),
			PlayerSpawn("fighter-b", "pilot-b"),
			EnemySpawn("enemy-1"),
		};
		var outcome = new BattleOutcome(
			"battle-1",
			EBattleResult.Lose,
			[
				OutcomeTestKit.Handoff("fighter-a", EType.Fighter, 0),
				OutcomeTestKit.Handoff("fighter-b", EType.Fighter, 3),
				OutcomeTestKit.Handoff("enemy-1", EType.Fighter, 1),
			]);
		var timeline = new ITimelineEntry[]
		{
			new Record<ImpactFacts>(new ImpactFacts("enemy-1", "fighter-a", default, default, 0, 80, 0, 80)),
			new Record<ImpactFacts>(new ImpactFacts("fighter-b", "enemy-1", default, default, 0, 10, 0, 10)),
		};

		var summary = BattleVictorySummaryBuilder.Build(
			outcome,
			spawns,
			PilotProgression.DefaultXpDifficulty,
			timeline,
			_ => null);

		Assert.Equal(2, summary.Pilots.Count);
		var scrapped = Assert.Single(summary.Pilots, row => row.DisplayName == "pilot-a");
		Assert.True(scrapped.IsScrapped);
		Assert.Equal(0, scrapped.ExperienceEarned);

		var survivor = Assert.Single(summary.Pilots, row => row.DisplayName == "pilot-b");
		Assert.False(survivor.IsScrapped);
		Assert.Equal(0, survivor.ExperienceEarned);
	}

	[Fact]
	public void Build_WinMarksScrappedPilotsWhenHullZero()
	{
		var spawns = new[]
		{
			PlayerSpawn("fighter-a", "pilot-a"),
			PlayerSpawn("fighter-b", "pilot-b"),
		};
		var outcome = WinOutcome(
			[
				OutcomeTestKit.Handoff("fighter-a", EType.Fighter, 0),
				OutcomeTestKit.Handoff("fighter-b", EType.Fighter, 2),
			],
			new Dictionary<string, int>(StringComparer.Ordinal)
			{
				["fighter-a"] = 50,
				["fighter-b"] = 50,
			});

		var summary = BattleVictorySummaryBuilder.Build(
			outcome,
			spawns,
			PilotProgression.DefaultXpDifficulty,
			[],
			_ => null);

		Assert.True(Assert.Single(summary.Pilots, row => row.DisplayName == "pilot-a").IsScrapped);
		Assert.False(Assert.Single(summary.Pilots, row => row.DisplayName == "pilot-b").IsScrapped);
	}

	[Fact]
	public void Build_UsesSnapshotPortraitWhenPilotNoLongerInRoster()
	{
		const string portraitId = "robot_v1:12345";
		var spawn = new BattleSpawn
		{
			Ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter),
			Pilot = new PilotBattleSnapshot("pilot-a", [], portraitId),
			Team = ETeam.Player,
			Faction = EFaction.Player,
		};
		var outcome = WinOutcome(
			[OutcomeTestKit.Handoff("fighter-a", EType.Fighter, 0)],
			new Dictionary<string, int>());

		var summary = BattleVictorySummaryBuilder.Build(
			outcome, [spawn], PilotProgression.DefaultXpDifficulty, [], _ => null);

		Assert.Equal(portraitId, Assert.Single(summary.Pilots).PortraitId);
	}

	[Fact]
	public void Build_ProjectsCommittedVictoryCoresAndKeepsOverflowSeparate()
	{
		var awarded = Core("awarded-core", ECoreModifierKind.ShieldPercent, 12);
		var converted = Core("overflow-core", ECoreModifierKind.HullFlatPoints, 20);
		var settlement = Settlement(awarded, converted, 17);

		var summary = BattleVictorySummaryBuilder.Build(
			WinOutcome([], new Dictionary<string, int>()),
			[],
			PilotProgression.DefaultXpDifficulty,
			[],
			_ => null,
			settlement);

		Assert.Same(settlement, summary.DropSettlement);
		Assert.True(summary.HasDropRewards);
		var gained = Assert.Single(summary.DropSettlement!.AwardedCores);
		Assert.Equal("awarded-core", gained.Core.Id);
		Assert.Equal(12, Assert.Single(gained.Core.Modifiers).Value);
		var overflow = Assert.Single(summary.DropSettlement.ScrapConversions);
		Assert.Equal("overflow-core", overflow.Core.Id);
		Assert.Equal(17, overflow.ScrapAlloy);
		Assert.DoesNotContain(
			overflow.Core.Id,
			summary.DropSettlement.AwardedCores.Select(item => item.Core.Id));
	}

	[Fact]
	public void Build_DoesNotProjectSettlementForDefeat()
	{
		var settlement = Settlement(
			Core("awarded-core", ECoreModifierKind.ShieldPercent, 12),
			Core("overflow-core", ECoreModifierKind.HullFlatPoints, 20),
			17);
		var outcome = new BattleOutcome("battle-1", EBattleResult.Lose, []);

		var summary = BattleVictorySummaryBuilder.Build(
			outcome,
			[],
			PilotProgression.DefaultXpDifficulty,
			[],
			_ => null,
			settlement);

		Assert.Null(summary.DropSettlement);
		Assert.False(summary.HasDropRewards);
	}

	[Fact]
	public void HasDropRewards_IsFalseForAnEmptyCommittedSettlement()
	{
		var summary = new BattleVictorySummary(
			[],
			new BattleDropSettlementResult("battle-1", [], []));

		Assert.False(summary.HasDropRewards);
		Assert.Equal(
			new BattleVictorySummary([]).PresentationKey(true, EBattleResult.Win),
			summary.PresentationKey(true, EBattleResult.Win));
	}

	[Fact]
	public void PresentationKey_ChangesWhenCommittedLootIdentityOrConversionChanges()
	{
		var original = new BattleVictorySummary(
			[],
			Settlement(
				Core("awarded-core", ECoreModifierKind.ShieldPercent, 12),
				Core("overflow-core", ECoreModifierKind.HullFlatPoints, 20),
				17));
		var changedIdentity = new BattleVictorySummary(
			[],
			Settlement(
				Core("different-awarded-core", ECoreModifierKind.ShieldPercent, 12),
				Core("overflow-core", ECoreModifierKind.HullFlatPoints, 20),
				17));
		var changedModifier = new BattleVictorySummary(
			[],
			Settlement(
				Core("awarded-core", ECoreModifierKind.ShieldPercent, 13),
				Core("overflow-core", ECoreModifierKind.HullFlatPoints, 20),
				17));
		var changedScrap = new BattleVictorySummary(
			[],
			Settlement(
				Core("awarded-core", ECoreModifierKind.ShieldPercent, 12),
				Core("overflow-core", ECoreModifierKind.HullFlatPoints, 20),
				18));

		var key = original.PresentationKey(true, EBattleResult.Win);
		Assert.NotEqual(key, changedIdentity.PresentationKey(true, EBattleResult.Win));
		Assert.NotEqual(key, changedModifier.PresentationKey(true, EBattleResult.Win));
		Assert.NotEqual(key, changedScrap.PresentationKey(true, EBattleResult.Win));
		Assert.Equal(
			new BattleVictorySummary([]).PresentationKey(true, EBattleResult.Lose),
			original.PresentationKey(true, EBattleResult.Lose));
	}

	[Fact]
	public void LootPresentationKey_ChangesWithoutRestartingScorecardWhenCoreIsScrapped()
	{
		var core = Core("loot-core", ECoreModifierKind.ShieldPercent, 12);
		var initial = new BattleVictorySummary([], Loot: new BattleVictoryLoot(
			[core], ResourceBundle.Of(ResourceId.ScrapAlloy, 20)));
		var scrapped = initial with
		{
			Loot = new BattleVictoryLoot([null], ResourceBundle.Of(ResourceId.ScrapAlloy, 50)),
		};

		Assert.NotEqual(initial.LootPresentationKey(), scrapped.LootPresentationKey());
		Assert.Equal(
			initial.PresentationKey(true, EBattleResult.Win),
			scrapped.PresentationKey(true, EBattleResult.Win));
	}

	private static BattleOutcome WinOutcome(
		IReadOnlyList<UnitStateHandoff> handoffs,
		IReadOnlyDictionary<string, int> performanceByUnitId) =>
		new("battle-1", EBattleResult.Win, handoffs, performanceByUnitId);

	private static BattleDropSettlementResult Settlement(CoreItem awarded, CoreItem converted, int scrap) =>
		new(
			"battle-1",
			[new BattleDropAwardedCore("battle-1", "enemy-awarded", awarded)],
			[new BattleDropConvertedToScrap("battle-1", "enemy-overflow", converted, scrap)]);

	private static CoreItem Core(string id, ECoreModifierKind modifier, int value) =>
		new(id, ECoreKind.Shield, 1, [new CoreModifier(modifier, value)]);

	private static BattleSpawn PlayerSpawn(string shipId, string pilotId) =>
		new()
		{
			Ship = ShipInstance.FromCatalog(shipId, EType.Fighter),
			Pilot = new PilotBattleSnapshot(pilotId, []),
			Team = ETeam.Player,
			Faction = EFaction.Player,
		};

	private static BattleSpawn EnemySpawn(string shipId) =>
		new()
		{
			Ship = ShipInstance.FromCatalog(shipId, EType.Fighter),
			Team = ETeam.Enemy,
			Faction = EFaction.TheOptimality,
		};
}
