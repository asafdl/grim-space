using GrimSpace.Battle.PilotCapabilities;
using GrimSpace.Components;
using GrimSpace.Tests.Run;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.PilotCapabilities;

namespace GrimSpace.Tests.Pilots;

[IntegrationTestSuite]
public sealed class PilotSkillTreeTests
{
	[Fact]
	public void SheetTooltipPreservesIconExplanationsWhenAddingOrigin()
	{
		var heat = new HudTooltipContent("Heat", "Heat explanation.");
		var shield = new HudTooltipContent("Shield", "Shield explanation.");
		var tooltip = new HudTooltipContent("Test", "[icon: Heat] [icon: Shield]")
		{
			IconTooltips = new Dictionary<string, HudTooltipContent>
			{
				["Heat"] = heat,
				["Shield"] = shield,
			},
		};
		var skill = new PilotSkillDefinition(
			EPilotSkillId.ShieldsUp,
			[EPilotCapabilityId.ShieldBoost],
			tooltip);

		var sheet = skill.SheetTooltip;

		Assert.Contains("Origin:", sheet.Details);
		Assert.NotNull(sheet.IconTooltips);
		Assert.Equal(heat, sheet.IconTooltips["Heat"]);
		Assert.Equal(shield, sheet.IconTooltips["Shield"]);
	}

	[Fact]
	public void Catalog_EverySkillGrantsSupportedCapability()
	{
		foreach (var skill in PilotSkillCatalog.All)
		{
			Assert.NotEmpty(skill.CapabilityIds);
			Assert.All(
				skill.CapabilityIds,
				capabilityId => Assert.True(
					BattlePilotCapabilities.Supports(capabilityId)
					|| StarMapPilotCapabilities.Supports(capabilityId)));
		}
	}

	[Fact]
	public void Progression_GrantsXpWithoutAutoLearning()
	{
		var pilot = PilotProgression.AddExperience(Pilot.CreateForShip("fighter-a"), 500);

		Assert.Empty(pilot.LearnedSkills);
		Assert.True(PilotProgression.LevelFor(pilot.ExperiencePoints) > pilot.ClaimedLevel);
	}

	[Theory]
	[InlineData(EPilotSkillId.ReinforcedHull, 2)]
	[InlineData(EPilotSkillId.ShieldsUp, 3)]
	[InlineData(EPilotSkillId.DodgeThis, 4)]
	[InlineData(EPilotSkillId.OverchargeEngines, 5)]
	[InlineData(EPilotSkillId.InTheFray, 6)]
	[InlineData(EPilotSkillId.IonizedPayload, 7)]
	public void SkillBecomesAvailableAtItsTierPlusOne(EPilotSkillId skill, int unlockLevel)
	{
		var pilot = Pilot.CreateForShip("fighter-a");
		var before = PilotProgression.AddExperience(pilot, PilotProgression.ExperienceForLevel(unlockLevel) - 1);
		var atUnlock = PilotProgression.AddExperience(before, 1);

		Assert.DoesNotContain(skill, PilotSkillAvailability.AvailableToLearn(before));
		Assert.Contains(skill, PilotSkillAvailability.AvailableToLearn(atUnlock));
	}

	[Fact]
	public void Learn_ConsumesOneUnclaimedLevelPick()
	{
		var pilot = PilotProgression.AddExperience(Pilot.CreateForShip("fighter-a"), 250);
		var available = PilotSkillAvailability.AvailableToLearn(pilot);
		Assert.NotEmpty(available);
		var pick = available[0];

		pilot = pilot.LearnPilotSkill(pick);

		Assert.Contains(pick, pilot.LearnedSkills);
		Assert.DoesNotContain(pick, PilotSkillAvailability.AvailableToLearn(pilot));
	}

	[Fact]
	public void Learn_RequiresUnclaimedLevel()
	{
		var pilot = Pilot.CreateForShip("fighter-a");

		Assert.Throws<InvalidOperationException>(() =>
			pilot.LearnPilotSkill(EPilotSkillId.ShieldsUp));
	}

	[Fact]
	public void Tree_FiltersByPilotAudience()
	{
		var scrapPilot = PilotFromBackground(EPilotBackgroundId.ScrapDrone);
		var corporatePilot = PilotFromBackground(EPilotBackgroundId.CorporateSlave);

		var scrapTree = PilotSkillAvailability.TreeFor(scrapPilot).Select(skill => skill.Id);
		var corporateTree = PilotSkillAvailability.TreeFor(corporatePilot).Select(skill => skill.Id);

		Assert.Contains(EPilotSkillId.DronesYearnForMines, scrapTree);
		Assert.DoesNotContain(EPilotSkillId.DronesYearnForMines, corporateTree);
	}

	[Fact]
	public void RunState_TryLearnUpdatesRegistry()
	{
		using var run = RunTestKit.CreateFighterSupportRun();
		var pilot = RunTestKit.StarterRangerPilot(run);
		run.PilotRegistry.Update(PilotProgression.AddExperience(pilot, 250));
		Assert.True(run.PilotRegistry.TryGet(pilot.Id, out pilot));

		var available = PilotSkillAvailability.AvailableToLearn(pilot);
		Assert.NotEmpty(available);
		var pick = available[0];
		Assert.True(run.TryLearnPilotSkill(pilot.Id, pick));
		Assert.True(run.PilotRegistry.TryGet(pilot.Id, out var updated));
		Assert.Contains(pick, updated.LearnedSkills);
	}

	[Fact]
	public void IdsForOperatorClass_IncludesGlobalAndClassSkillsOnly()
	{
		var ranger = PilotSkillCatalog.IdsForOperatorClass(EOperatorClassId.SpaceRanger);
		var support = PilotSkillCatalog.IdsForOperatorClass(EOperatorClassId.Support);
		var tank = PilotSkillCatalog.IdsForOperatorClass(EOperatorClassId.Tank);

		Assert.Contains(EPilotSkillId.ReinforcedHull, ranger);
		Assert.Contains(EPilotSkillId.DodgeThis, ranger);
		Assert.DoesNotContain(EPilotSkillId.Brace, ranger);
		Assert.DoesNotContain(EPilotSkillId.DronesYearnForMines, ranger);

		Assert.Contains(EPilotSkillId.Brace, support);
		Assert.Contains(EPilotSkillId.DefensiveManeuvers, support);
		Assert.DoesNotContain(EPilotSkillId.DodgeThis, support);

		Assert.Contains(EPilotSkillId.ReactiveShields, tank);
		Assert.Contains(EPilotSkillId.InTheFray, tank);
		Assert.DoesNotContain(EPilotSkillId.Brace, tank);
	}

	[Fact]
	public void Tree_FiltersSupportClassSkills()
	{
		var supportPilot = Pilot.FromRecruitProfile(
			"miner-a",
			new PilotRecruitProfile(
				"Support Test",
				"pilot_01",
				EPilotBackgroundId.CorporateSlave,
				classId: EOperatorClassId.Support));

		var tree = PilotSkillAvailability.TreeFor(supportPilot).Select(skill => skill.Id).ToArray();

		Assert.Contains(EPilotSkillId.Brace, tree);
		Assert.Contains(EPilotSkillId.DefensiveManeuvers, tree);
		Assert.DoesNotContain(EPilotSkillId.DodgeThis, tree);
		Assert.DoesNotContain(EPilotSkillId.ReactiveShields, tree);
	}

	[Fact]
	public void TreeFor_TankExcludesOtherClassSkills()
	{
		var tankPilot = Pilot.FromRecruitProfile(
			"gooper-a",
			new PilotRecruitProfile(
				"Tank Test",
				"pilot_01",
				EPilotBackgroundId.CorporateSlave,
				classId: EOperatorClassId.Tank));

		var tree = PilotSkillAvailability.TreeFor(tankPilot).Select(skill => skill.Id).ToArray();

		Assert.Contains(EPilotSkillId.InTheFray, tree);
		Assert.Contains(EPilotSkillId.DefensiveManeuvers, tree);
		Assert.Contains(EPilotSkillId.ReactiveShields, tree);
		Assert.DoesNotContain(EPilotSkillId.DodgeThis, tree);
		Assert.DoesNotContain(EPilotSkillId.Brace, tree);
	}

	private static Pilot PilotFromBackground(EPilotBackgroundId backgroundId) =>
		Pilot.FromRecruitProfile(
			"fighter-a",
			new PilotRecruitProfile(
				"Test Pilot",
				"pilot_01",
				backgroundId,
				classId: EOperatorClassId.SpaceRanger));
}
