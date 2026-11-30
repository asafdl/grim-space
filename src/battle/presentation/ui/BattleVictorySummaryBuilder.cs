using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Presentation;
using GrimSpace.Core.Actions;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.Presentation.Facilities;

namespace GrimSpace.Battle.Presentation.Ui;

public static class BattleVictorySummaryBuilder
{
	public static BattleVictorySummary Build(
		BattleOutcome outcome,
		IReadOnlyList<BattleSpawn> spawns,
		int xpDifficulty,
		IReadOnlyList<ITimelineEntry> timeline,
		Func<string, Pilot?> resolvePilot,
		BattleDropSettlementResult? dropSettlement = null)
	{
		ArgumentNullException.ThrowIfNull(outcome);
		ArgumentNullException.ThrowIfNull(spawns);
		ArgumentNullException.ThrowIfNull(timeline);
		ArgumentNullException.ThrowIfNull(resolvePilot);
		if (dropSettlement is not null
			&& !string.Equals(dropSettlement.BattleId, outcome.BattleId, StringComparison.Ordinal))
			throw new InvalidOperationException("Battle drop settlement does not match the scorecard outcome.");

		var handoffs = outcome.StateHandoffs.ToDictionary(h => h.Id, StringComparer.Ordinal);
		var playerUnitIds = spawns
			.Where(spawn => spawn.Team == ETeam.Player)
			.Select(spawn => spawn.Ship.Id)
			.ToHashSet(StringComparer.Ordinal);
		var performance = BattleUnitPerformance.ForPlayerUnits(timeline, playerUnitIds);
		var xpGrants = PilotProgression.RewardsFor(
			spawns,
			outcome,
			xpDifficulty,
			pilotId => resolvePilot(pilotId)?.LearnedSkills ?? Array.Empty<EPilotSkillId>(),
			pilotId => resolvePilot(pilotId)?.BackgroundId);

		var pilotRows = new List<BattleVictoryPilotRow>();
		foreach (var spawn in spawns)
		{
			if (spawn.Team != ETeam.Player || string.IsNullOrEmpty(spawn.PilotId))
				continue;

			handoffs.TryGetValue(spawn.Ship.Id, out var handoff);
			var totals = performance.GetValueOrDefault(spawn.Ship.Id);
			xpGrants.TryGetValue(spawn.PilotId, out var xp);

			var pilot = resolvePilot(spawn.PilotId);
			var gearTier = handoff?.GearTier ?? EShipGearTier.T0;
			// Registry may already include this fight's grant (applied on outcome commit).
			var currentXp = pilot?.ExperiencePoints ?? 0;
			var experienceBefore = currentXp >= xp ? currentXp - xp : currentXp;
			var experienceAfter = experienceBefore + xp;
			var isScrapped = handoff is { CurrentHullPoints: <= 0 };
			pilotRows.Add(new BattleVictoryPilotRow(
				pilot?.DisplayLabel ?? spawn.PilotId,
				pilot?.PortraitId ?? spawn.Pilot?.PortraitId ?? PilotPortraitId.Default,
				PilotHireDisplay.ShipPackageLine(spawn.Ship.Spec.Chassis, gearTier),
				totals.Dealt,
				totals.Taken,
				totals.HealingDone,
				xp,
				experienceBefore,
				experienceAfter,
				BattlePerformanceScore.Grade(totals.Dealt, totals.Taken, totals.HealingDone),
				isScrapped));
		}

		pilotRows.Sort((left, right) =>
		{
			var byScore = BattlePerformanceScore
				.Points(right.DamageDealt, right.DamageTaken, right.HealingDone)
				.CompareTo(BattlePerformanceScore.Points(
					left.DamageDealt,
					left.DamageTaken,
					left.HealingDone));
			return byScore != 0
				? byScore
				: string.Compare(left.DisplayName, right.DisplayName, StringComparison.Ordinal);
		});

		return new BattleVictorySummary(
			pilotRows,
			outcome.Result == EBattleResult.Win ? dropSettlement : null);
	}
}
