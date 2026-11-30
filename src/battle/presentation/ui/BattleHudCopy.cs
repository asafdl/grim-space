using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.PilotCapabilities;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Units;
using GrimSpace.Application;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Specs;

namespace GrimSpace.Battle.Presentation.Ui;

internal static class BattleHudCopy
{
	public const string TurnLabel = "Turn {0}";
	public const string PauseMenuTitle = "Paused";
	public const string Continue = "Continue";
	public const string Retire = "Retire";
	public const string Restart = "Restart";
	public const string MainMenu = "Main Menu";

	public static BattleHudTooltipContent HullTooltip(int current, int max) =>
		new(
			"Hull",
			"Unshielded damage hits hull, at 0 you're destroyed.",
			$"[icon: {Icon.Hull}, text: {current}/{max}]");

	public static BattleHudTooltipContent ShieldsTooltip(
		ESpatialOrientation face,
		int current,
		int max,
		int regenerationPerTurn = 0) =>
		new(
			$"{FaceName(face)} Shields",
			"The face toward the attacker absorbs the hit.",
			$"[icon: {Icon.Shield}, text: {current}/{max}]" +
			(regenerationPerTurn > 0 && max > 0 ? $"\n[icon: {Icon.Regeneration}, text: +{regenerationPerTurn} / turn]" : string.Empty));

	public static BattleHudTooltipContent ActionPointsTooltip(UnitDisplayState unit) =>
		new(
			null,
			"Moves cost Action Points. Heat is rounded per action.",
			$"[icon: {Icon.CurrentActionPoints}] [icon: {Icon.Heat}, text: +{(unit.HeatProfile.Participates ? unit.Maneuverability.HeatPerActionPoint : 0m):0.##} per point]");

	public static BattleHudTooltipContent ManeuverPointsTooltip(UnitDisplayState unit) =>
		new(
			null,
			"Yaw, pitch, and roll maneuvers cost Maneuver Points. Heat is rounded per action.",
			$"[icon: {Icon.CurrentManeuverPoints}] [icon: {Icon.Heat}, text: +{(unit.HeatProfile.Participates ? unit.Maneuverability.HeatPerManeuverPoint : 0m):0.##} per point]");

	public const string EndTurnTooltip = "Execute your queued actions and end your turn.";
	public const string ActionUnavailable = "Action is no longer available";

	public const string FocusTooltip = "Refocus camera on your active unit.";
	public const string CycleTargetTooltip = "Cycle targeting reticle.";
	public static string UndoTooltip =>
		$"Undo your last action this turn.";
	public const string BackToPlayer = "Back";
	public const string BackToPlayerTooltip = "Return to your ship and resume planning.";

	public const string ActionLogTitle = "Action Log";

	public const string Reset = "Reset";
	public const string ReturnToStarMap = "Return to Star Map";
	public const string ReturnToMainMenu = "Main Menu";
	public const string VictoryTitle = "Victory";
	public const string DefeatTitle = "Objective Failed";
	public const string ScrappedStamp = "SCRAP";
	public const string ItemDropsHeading = "Battle Item Drops";
	public const string RecoveredCoresHeading = "Recovered Cores";
	public const string OverflowScrapHeading = "Overflow Converted to Scrap";
	public const string CoreAwardedTooltip = "Added to fleet inventory.";
	public const string StashFullConversionMetadata = "Converted because the core stash was full";
	public const string OverflowConversionTooltip =
		"Not added to fleet inventory; converted to scrap alloy because the core stash was full.";

	public static string ScorecardTitle(EBattleResult result) =>
		result == EBattleResult.Lose ? DefeatTitle : VictoryTitle;

	public static string VictoryPilotPerformanceMetadata(
		int damageDealt,
		int damageTaken,
		int healingDone,
		int experience,
		bool isScrapped = false) =>
		$"Damage done {damageDealt} · Damage taken {damageTaken} · Healing done {healingDone}\n"
		+ (isScrapped
			? ScrappedStamp
			: experience > 0 ? $"+{experience} XP" : "No XP");

	public static string Turn(int turnNumber) => string.Format(TurnLabel, turnNumber);

	public static string Charges(int current, int max) => $"{current}/{max}";
	public static string ResourcePoints(string resource, int current, int allotted) =>
		$"{resource} {current}/{allotted}";

	public static string FaceName(ESpatialOrientation face) =>
		face switch
		{
			ESpatialOrientation.Forward => "Forward",
			ESpatialOrientation.Retro => "Aft",
			ESpatialOrientation.Starboard => "Starboard",
			ESpatialOrientation.Port => "Port",
			ESpatialOrientation.Dorsal => "Dorsal",
			ESpatialOrientation.Ventral => "Ventral",
			_ => face.ToString(),
		};

	public static string FaceAbbrev(ESpatialOrientation face) =>
		face switch
		{
			ESpatialOrientation.Forward => "F",
			ESpatialOrientation.Retro => "A",
			ESpatialOrientation.Starboard => "S",
			ESpatialOrientation.Port => "P",
			ESpatialOrientation.Dorsal => "D",
			ESpatialOrientation.Ventral => "V",
			_ => face.ToString(),
		};

	public static string PickTargets(int picked, int max) =>
		max == 1 ? "Pick an enemy" : $"Pick targets ({picked}/{max})";

	public static string TargetPickProgress(int picked, int max) => $"{picked}/{max}";

	public static BattleHudTooltipContent ScrapDroneSwarmTooltipFor(UnitDisplayState unit) =>
		FirstInstalled<ScrapDroneSwarmSpec>(unit, EAbilityKind.ScrapDroneSwarm) is { } swarm
			? ScrapDroneSwarmTooltipFor(swarm)
			: new BattleHudTooltipContent("Scrap Drone Swarm", string.Empty);

	public static BattleHudTooltipContent LightningCannonTooltipFor(UnitDisplayState unit) =>
		FirstInstalled<LightningCannonSpec>(unit, EAbilityKind.LightningCannon) is { } cannon
			? LightningCannonTooltipFor(cannon)
			: new BattleHudTooltipContent("Lightning Cannon", string.Empty);

	public static BattleHudTooltipContent VoidBombTooltipFor(UnitDisplayState unit) =>
		FirstInstalled<VoidBombLauncherSpec>(unit, EAbilityKind.VoidBombLauncher) is { } launcher
			? VoidBombTooltipFor(launcher)
			: new BattleHudTooltipContent("Void bomb", string.Empty);

	public static BattleHudTooltipContent DetonateTooltipFor(UnitDisplayState unit) =>
		unit.Projectile is { } projectile
			? DetonateTooltipFor(projectile)
			: new BattleHudTooltipContent("Detonate", string.Empty);

	public static BattleHudTooltipContent ShieldsUpTooltipFor(UnitDisplayState unit)
	{
		var definition = PilotSkillCatalog.Get(EPilotSkillId.ShieldsUp);
		var mechanics =
			$"[icon: {Icon.CurrentActionPoints}, text: -{ShieldsUpDef.NextTickApPenalty} next turn]\n[icon: {Icon.Heat}, text: +{PilotHeat(unit)}]";
		var details = string.IsNullOrWhiteSpace(definition.Tooltip.Details)
			? mechanics
			: $"{definition.Tooltip.Details}\n{mechanics}";
		return new BattleHudTooltipContent(
			definition.Tooltip.Title,
			definition.Tooltip.Body,
			details);
	}

	public static BattleHudTooltipContent OverchargeEnginesTooltipFor(UnitDisplayState unit)
	{
		var definition = PilotSkillCatalog.Get(EPilotSkillId.OverchargeEngines);
		var mechanics =
			$"[icon: {Icon.CurrentActionPoints}, text: Refresh up to {PilotSkillPercents.OverchargeEngines.RefreshedAp}]\n[icon: {Icon.Cooldown}, text: {PilotSkillPercents.OverchargeEngines.CooldownTurns} turns]\n[icon: {Icon.CurrentActionPoints}, text: -{PilotSkillPercents.OverchargeEngines.NextTurnApPenalty} next turn]";
		var details = string.IsNullOrWhiteSpace(definition.Tooltip.Details)
			? mechanics
			: $"{definition.Tooltip.Details}\n{mechanics}";
		return new BattleHudTooltipContent(
			definition.Tooltip.Title,
			definition.Tooltip.Body,
			details);
	}

	public static BattleHudTooltipContent HeatVentsTooltipFor(UnitDisplayState unit)
	{
		var definition = PilotSkillCatalog.Get(EPilotSkillId.HeatVents);
		var mechanics =
			$"[icon: {Icon.CurrentActionPoints}, text: -{PilotSkillPercents.HeatVents.ApCost}]\n[icon: {Icon.Heat}, text: -{PilotSkillPercents.HeatVents.HeatReleased}]\n[icon: {Icon.Cooldown}, text: 1 per turn]";
		var details = string.IsNullOrWhiteSpace(definition.Tooltip.Details)
			? mechanics
			: $"{definition.Tooltip.Details}\n{mechanics}";
		return new BattleHudTooltipContent(
			definition.Tooltip.Title,
			definition.Tooltip.Body,
			details);
	}

	public static BattleHudTooltipContent BraceTooltipFor(UnitDisplayState unit)
	{
		var definition = PilotSkillCatalog.Get(EPilotSkillId.Brace);
		var mechanics =
			$"[icon: {Icon.Heat}, text: +{PilotHeat(unit)}]\n[icon: {Icon.Cooldown}, text: 1 per turn]";
		var details = string.IsNullOrWhiteSpace(definition.Tooltip.Details)
			? mechanics
			: $"{definition.Tooltip.Details}\n{mechanics}";
		return new BattleHudTooltipContent(
			definition.Tooltip.Title,
			definition.Tooltip.Body,
			details);
	}

	public static BattleHudTooltipContent MarkWeakspotTooltipFor(UnitDisplayState unit)
	{
		var definition = PilotSkillCatalog.Get(EPilotSkillId.MarkWeakspot);
		var mechanics =
			$"[icon: {Icon.Heat}, text: +{PilotHeat(unit)}]\n[icon: {Icon.Cooldown}, text: {PilotSkillPercents.MarkWeakspot.CooldownTurns} turns]";
		var details = string.IsNullOrWhiteSpace(definition.Tooltip.Details)
			? mechanics
			: $"{definition.Tooltip.Details}\n{mechanics}";
		return new BattleHudTooltipContent(
			definition.Tooltip.Title,
			definition.Tooltip.Body,
			details);
	}

	public static BattleHudTooltipContent ProtectionDroneTooltipFor(UnitDisplayState unit) =>
		FirstInstalled<ProtectionDroneSpec>(unit, EAbilityKind.ProtectionDrone) is { } drone
			? ProtectionDroneTooltipFor(drone)
			: new BattleHudTooltipContent("Protection Drone", string.Empty);

	public static BattleHudTooltipContent ProtectionDroneTooltipFor(ProtectionDroneSpec drone) =>
		new(
			"Protection Drone",
			$"Send a drone to an ally, granting {100 - drone.DamageTakenPercent}% damage resistance from each hit for {drone.BuffDurationEndPasses} turns.",
			$"[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(drone.HeatCost)}]\n[icon: {Icon.Cooldown}, text: {drone.CooldownTurns} turns]");

	public static BattleHudTooltipContent RamTooltipFor(UnitDisplayState unit) =>
		FirstInstalled<RamSpec>(unit, EAbilityKind.Ram) is { } ram
			? RamTooltipFor(ram)
			: new BattleHudTooltipContent("Ram", string.Empty);

	public static BattleHudTooltipContent RamTooltipFor(RamSpec ram) =>
		new(
			"Ram",
			$"Smash into an enemy up to [icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(ram.Range)}].",
			$"[icon: {Icon.Damage}, text: {ram.Damage}]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(ram.HeatCost)}]");

	public static BattleHudTooltipContent HighVelocityRodTooltipFor(UnitDisplayState unit)
	{
		var rod = FirstInstalled<HighVelocityRodSpec>(unit, EAbilityKind.HighVelocityRod)
			?? throw new InvalidOperationException("High Velocity Rod tooltip requires an installed rod.");
		return new BattleHudTooltipContent(
			"High Velocity Rod",
			$"Fire up to [icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(rod.Range)}], Crit when hitting hull.",
			$"[icon: {Icon.Damage}, text: {rod.Damage}] [icon: {Icon.Crit}, text: x{rod.HullBreachDamagePercent / 100m:0.##}]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(rod.HeatCost)}]");
	}

	public static BattleHudTooltipContent StingTooltipFor(UnitDisplayState unit)
	{
		var sting = FirstInstalled<StingSpec>(unit, EAbilityKind.Sting)
			?? throw new InvalidOperationException("Sting tooltip requires an installed Sting.");
		return new BattleHudTooltipContent(
			"Sting",
			$"Fire at the first ship up to [icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(sting.Range)}]. Deals {sting.ShieldDamageBonusPercent}% bonus shield damage.",
			$"[icon: {Icon.Damage}, text: {sting.Damage}]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(sting.HeatCost)}]");
	}

	public static BattleHudTooltipContent RoadsWeDontNeedRoadsTooltipFor(UnitDisplayState unit)
	{
		var jump = FirstInstalled<RoadsWeDontNeedRoadsSpec>(unit, EAbilityKind.RoadsWeDontNeedRoads)
			?? throw new InvalidOperationException("Jump tooltip requires an installed jump ability.");
		return new(
			"Roads? We Don't Need Roads",
			$"Teleport [icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(jump.Range)}] in the selected direction. Reset cooldown on kill.",
			$"[icon: {Icon.Cooldown}, text: {jump.CooldownTurns} turns] [icon: {Icon.KillReset}]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(jump.HeatCost)}]");
	}

	public static BattleHudTooltipContent SpawnRepurposedMinerTooltipFor(UnitDisplayState unit) =>
		FirstInstalled<MinerBaySpec>(unit, EAbilityKind.MinerBay) is { } bay
			? SpawnRepurposedMinerTooltipFor(bay)
			: new BattleHudTooltipContent("Deploy Repurposed Miner", string.Empty);

	public static BattleHudTooltipContent HeatTooltip(
		HeatSpec profile)
	{
		return new(
			"Heat",
			$"When reaching max [icon: {Icon.Heat}] enter [icon: {Icon.Overdrive}] for this turn then [icon: {Icon.Overheat}] next turn.",
			$"[icon: {Icon.Heat}, text: -{profile.ClearPerTurn} / turn ]\n[icon: {Icon.Overdrive}][icon: {Icon.Damage}, text: +{HeatChangeEffect.OverdriveDamageBonusPercent}%]\n[icon: {Icon.Overheat}, text: All abilities go on][icon: {Icon.Cooldown}]");
	}

	public static BattleHudTooltipContent HazardTooltipFor(Hazard hazard) => (hazard switch
	{
		CryoPlume => new(
			"Cryo-Plume",
			"Vented coolant from a ruptured station line.",
			$"[icon: {Icon.Heat}, text: -{CryoPlume.HeatCleared} when moving through ]\n[icon: {Icon.Heat}, text: -{CryoPlume.HeatCleared} more when starting a turn inside ]"),
		IonStorm => new(
			"Ion Storm",
			"Charged gas cloud.",
			$"[icon: {Icon.Shield}, text: +{IonStorm.ShieldPercentOfFaceMax}% temporary shields on entry ]\n[icon: {Icon.Overdrive}, text:  Go into overdrive on entry ]"),
		GoopHazard => new("Goop", "Blocks ability fire. Ships can move through it."),
		AsteroidBelt belt => new(
			"Asteroid Belt Cover",
			$"Ships can hide from attacks here. Each attack that hits it strips cover.",
			$"[icon: {Icon.Shield}, text: -{belt.DamageResistancePercent}% damage taken inside ]\n[icon: {Icon.Damage}, text: -{100 - AsteroidBelt.OutgoingDamageRetainedPercent}% damage dealt from inside ]"),
		GravityWell => new(
			"Gravity Well",
			"Distortions of space-time allow for free movement around the well, provided you follow the gravity curves.",
			$"[icon: {Icon.CurrentActionPoints}, text:  Free in specified directions around the well]"),
		_ => BattleHudTooltipContent.Plain(hazard.GetType().Name),
	}) with { Extendable = true };

	public static BattleHudTooltipContent ScrapDroneSwarmTooltipFor(ScrapDroneSwarmSpec swarm) =>
		new(
			"Scrap Drone Swarm",
			$"Short-range [icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(swarm.BurstRange + 1)}] homing drones. Damages enemies and heals allies in the burst.",
			$"[icon: {Icon.Damage}, text: {swarm.Damage}] [icon: {Icon.Heal}, text: {swarm.Heal}]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(swarm.HeatCost)}]");

	public static BattleHudTooltipContent LightningCannonTooltipFor(LightningCannonSpec lightningCannon) =>
		new(
			"Lightning Cannon",
			$"[icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(lightningCannon.LineLength)}] beam. Chains up to {lightningCannon.MaxChains} times within [icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(lightningCannon.ChainRange)}].\n" +
			$"-{lightningCannon.ChainFalloffPercentPerHop}% per chain hop.",
			$"[icon: {Icon.Damage}, text: {lightningCannon.Damage}]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(lightningCannon.HeatCost)}]");

	public static BattleHudTooltipContent GoopGunTooltipFor(UnitDisplayState unit) =>
		FirstInstalled<GoopGunSpec>(unit, EAbilityKind.GoopGun) is { } goop
			? GoopGunTooltipFor(goop)
			: new BattleHudTooltipContent("Goop Gun", string.Empty);

	public static BattleHudTooltipContent GoopGunTooltipFor(GoopGunSpec goop) =>
		new(
			"Goop Gun",
			$"Coats a {goop.HalfWidth * 2 + 1} x {goop.HalfHeight * 2 + 1} area in blocking goop " +
			$"[icon: {Icon.Range}, text: {BattleDistance.ApproximateCells(goop.Range)}] away for {goop.DurationTicks} {(goop.DurationTicks == 1 ? "turn" : "turns")}.\n" +
			$"Recoil pushes you opposite direction {BattleDistance.ApproximateCells(goop.RecoilCells)}.",
			$"[icon: {Icon.Cooldown}, text: {goop.UnavailableTurns} {(goop.UnavailableTurns == 1 ? "turn" : "turns")}]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(goop.HeatCost)}]");

	public static BattleHudTooltipContent VoidBombTooltipFor(VoidBombLauncherSpec launcher) =>
		new(
			"Void bomb",
			$"Fires a homing bomb that travels for {launcher.FuelTurns} turns. Beware of hitting yourself!\n" +
			$"Detonation radius: {BattleDistance.ApproximateCells(launcher.BlastRadius)}.",
			$"[icon: {Icon.Damage}, text: {launcher.BlastDamage}]\n[icon: {Icon.Cooldown}, text: {launcher.CooldownTurns} turns]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(launcher.HeatCost)}]");

	public static BattleHudTooltipContent DetonateTooltipFor(VoidBombProjectile projectile) =>
		new(
			"Detonate",
			$"Blast radius: {BattleDistance.ApproximateCells(projectile.BlastRadius)}.\n" +
			$"Triggers when an enemy is in range, or automatically when fuel runs out.\n" +
			$"Fuel: {projectile.FuelTurns} turns after launch.",
			$"[icon: {Icon.Damage}, text: {projectile.BlastDamage}]");

	public static BattleHudTooltipContent SpawnRepurposedMinerTooltipFor(MinerBaySpec bay) =>
		new(
			"Deploy Repurposed Miner",
			$"Launches a repurposed miner ship from the ventral bay.\n" +
			$"Max living repurposed miners: {bay.MaxLivingChildren}.",
			$"[icon: {Icon.Cooldown}, text: {bay.CooldownTurns} turns]\n[icon: {Icon.Heat}, text: +{HeatChangeEffect.RoundAmount(bay.HeatCost)}]");

	private static int PilotHeat(UnitDisplayState unit) =>
		unit.HeatProfile.Participates ? HeatChangeEffect.RoundAmount(unit.HeatProfile.PilotAbilityHeatCost) : 0;

	private static T? FirstInstalled<T>(UnitDisplayState unit, EAbilityKind kind)
		where T : AbilitySpec =>
		unit.Loadout.InstalledAbilities
			.FirstOrDefault(installed => installed.Spec.Kind == kind)
			?.Spec as T;
}
