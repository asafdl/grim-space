using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Components;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Ui;

[BattleTestSuite]
public sealed class AbilityHudTooltipCalculationTests
{
	[Fact]
	public void ScrapDroneTooltipShowsDamageAndHealingAfterActorSkillModifiers()
	{
		var state = BattleTestFixture.ScrapPlayer(Coord.Zero).State;
		state.Loadout = state.Loadout with
		{
			WeaponDamagePercent = 10,
			OverdriveDamageBonusPercent = 20,
		};
		state.Overdrive = true;
		state.Statuses.Add(new ThirstForScrap { Stacks = 2 });
		state.Statuses.Add(new OutgoingDamageBonus());
		state.Statuses.Add(new ScrapDroneSwarmDamageBonus());
		state.Statuses.Add(new HealBonus());
		state.Statuses.Add(new HealPenalty());
		var unit = UnitDisplayState.Capture(state, ActorRuntime.From(null));
		var swarm = Assert.IsType<ScrapDroneSwarmSpec>(
			state.FindInstalled(EAbilityKind.ScrapDroneSwarm)!.Spec);
		var expectedDamage = Defense.ScalePercent(
			swarm.Damage,
			100
				+ state.Loadout.WeaponDamagePercent
				+ state.Loadout.OverdriveDamageBonusPercent
				+ 2 * PilotSkillPercents.ThirstForScrap.DamageBonusPercentPerKill
				+ PilotSkillPercents.AsteroidSurfer.OutgoingDamageBonusPercent
				+ PilotSkillPercents.ScrapDrone.SwarmDamageBonusPercent);
		var expectedHealing = Defense.ScalePercent(
			Defense.ScalePercent(
				swarm.Heal,
				100 + PilotSkillPercents.ICanFixThat.HealBonusPercent),
			PilotSkillPercents.RoughPatchJob.HealTakenPercent);

		var tooltip = BattleHudCopy.ScrapDroneSwarmTooltipFor(unit);

		Assert.Contains($"[icon: Damage, text: {expectedDamage}]", tooltip.Details);
		Assert.Contains($"[icon: Heal, text: {expectedHealing}]", tooltip.Details);
		Assert.DoesNotContain("Base damage:", tooltip.Details);
		Assert.DoesNotContain("Overdrive", tooltip.Details);
		Assert.DoesNotContain("Thirst for Scrap", tooltip.Details);

		var breakdown = Assert.IsAssignableFrom<IReadOnlyDictionary<string, HudTooltipContent>>(
			tooltip.IconTooltips)["Damage"];
		var rows = Assert.IsAssignableFrom<IReadOnlyList<HudTooltipRow>>(breakdown.Rows);
		Assert.Equal(new HudTooltipRow("Base", swarm.Damage.ToString(), "Damage"), rows[0]);
		Assert.Contains(new HudTooltipRow("Overdrive", "+20%", "Overdrive"), rows);
		Assert.Contains(new HudTooltipRow("Thirst for Scrap x2", "+20%", "Damage"), rows);
		Assert.Contains(new HudTooltipRow("Scrap Drone", "+15%", "ScrapDroneSwarm"), rows);
		Assert.Equal(
			new HudTooltipRow("Total", expectedDamage.ToString(), "Damage", expectedDamage - swarm.Damage),
			rows[^1]);
	}
}
