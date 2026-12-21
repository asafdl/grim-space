using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Ids;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Engine;
using GrimSpace.Core.Ids;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.Factions;

namespace GrimSpace.Battle.Units;

public static class Factory
{
	private const int PilotInitiativePenalty = 10;

	public static EFaction DefaultFactionFor(ETeam team) =>
		team == ETeam.Player ? EFaction.Player : EFaction.TheOptimality;

	public static Unit Create(BattleSpawn spawn) =>
		Create(spawn, spawn.Position, spawn.Fore, spawn.Dorsal);

	internal static Unit Create(BattleSpawn spawn, Coord position, Coord fore, Coord dorsal)
	{
		var unit = Create(
			spawn.Ship,
			spawn.Team,
			spawn.Faction,
			position,
			spawn.ExecutionAgent,
			fore,
			dorsal);
		ApplyPilotSpawnModifiers(unit.State, spawn.Pilot);
		return unit;
	}

	private static void ApplyPilotSpawnModifiers(State state, PilotBattleSnapshot? pilot)
	{
		if (pilot is null)
			return;

		if (pilot.CapabilityGrants.Any(grant =>
				grant.CapabilityId == EPilotCapabilityId.InitiativePenalty))
			state.Initiative -= PilotInitiativePenalty;

		ApplyBaseHullPenalty(state, pilot);
		ApplyBaseHullFlatModifiers(state, pilot);
		ApplyBaseShieldFlatModifiers(state, pilot);

		if (!state.HeatProfile.Participates)
			return;

		var profile = state.HeatProfile;
		var capacity = profile.Capacity;
		var gainMultiplier = 1m;

		foreach (var grant in pilot.CapabilityGrants)
		{
			if (grant.CapabilityId != EPilotCapabilityId.HeatGainReduction)
				continue;
			var retainPercent = PilotSkillPercents.CloggedVents.HeatGainTakenPercent;
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retainPercent, 0);
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(retainPercent, 100);
			gainMultiplier *= retainPercent / 100m;
		}

		var gainBonusPercent = 0;
		foreach (var grant in pilot.CapabilityGrants)
		{
			if (grant.CapabilityId != EPilotCapabilityId.HeatGainBonus)
				continue;
			gainBonusPercent += HeatGainBonusPercentFor(grant);
		}
		if (gainBonusPercent > 0)
			gainMultiplier *= (100 + gainBonusPercent) / 100m;

		var heatCapacityBonusStacks = pilot.CapabilityGrants.Count(grant =>
			grant.CapabilityId == EPilotCapabilityId.HeatCapacityBonus);
		if (heatCapacityBonusStacks > 0 && capacity is > 0)
		{
			var capacityBonusPercent =
				heatCapacityBonusStacks * PilotSkillPercents.SynthSinger.HeatCapacityBonusPercent;
			capacity = ScalePercent(capacity.Value, 100 + capacityBonusPercent);
		}

		var heatCapacityPenaltyStacks = pilot.CapabilityGrants.Count(grant =>
			grant.CapabilityId == EPilotCapabilityId.HeatCapacityPenalty);
		if (heatCapacityPenaltyStacks > 0 && capacity is > 0)
		{
			var penaltyPercent = PilotSkillPercents.FurnaceCore.HeatCapacityPenaltyPercent;
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(penaltyPercent, 100);
			for (var i = 0; i < heatCapacityPenaltyStacks; i++)
				capacity = ScalePercent(capacity.Value, 100 - penaltyPercent);
		}

		if (gainMultiplier == 1m && capacity == profile.Capacity)
			return;

		var gain = gainMultiplier;
		state.Loadout = state.Loadout with
		{
			InstalledAbilities = state.Loadout.InstalledAbilities
				.Select(ability => ability.WithHeatAmounts(
					ability.Spec.HeatGenerated * gain,
					ability.Spec.HeatCost))
				.ToArray(),
		};
		state.Maneuverability = state.Maneuverability.WithHeatCosts(
			state.Maneuverability.HeatPerActionPoint * gain,
			state.Maneuverability.HeatPerManeuverPoint * gain);
		state.HeatProfile = new HeatSpec(capacity, profile.ClearPerTurn, profile.PilotAbilityHeatCost * gain);
	}

	private static int HeatGainBonusPercentFor(PilotCapabilityGrant grant) =>
		grant.Source switch
		{
			{ Kind: EPilotCapabilitySourceKind.Quirk, Id: nameof(EPilotQuirkId.RadiatorFanatic) } =>
				PilotSkillPercents.RadiatorFanatic.HeatGainBonusPercent,
			{ Kind: EPilotCapabilitySourceKind.Background, Id: nameof(EPilotBackgroundId.CyberJunkie) } =>
				PilotSkillPercents.CyberJunkie.HeatGainBonusPercent,
			{ Kind: EPilotCapabilitySourceKind.Background, Id: nameof(EPilotBackgroundId.PodRacer) } =>
				PilotSkillPercents.PodRacer.HeatGainBonusPercent,
			{ Kind: EPilotCapabilitySourceKind.Quirk, Id: nameof(EPilotQuirkId.IceGears) } =>
				PilotSkillPercents.PodRacer.HeatGainBonusPercent,
			_ => PilotSkillPercents.SynthSinger.HeatGainBonusPercent,
		};

	private static void ApplyBaseHullPenalty(State state, PilotBattleSnapshot pilot)
	{
		var stacks = pilot.CapabilityGrants.Count(grant =>
			grant.CapabilityId == EPilotCapabilityId.BaseHullPenalty);
		if (stacks <= 0)
			return;

		var retainPercent = PilotSkillPercents.BeanCounter.BaseHullPercent;
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retainPercent, 0);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(retainPercent, 100);

		var oldBase = state.Loadout.BaseHullPoints;
		var oldCurrent = state.CurrentHullPoints;
		var newBase = oldBase;
		for (var i = 0; i < stacks; i++)
			newBase = ScalePercent(newBase, retainPercent);

		var missing = System.Math.Max(0, oldBase - oldCurrent);
		state.HullHandoffBasePoints ??= oldBase;
		state.Loadout = state.Loadout with { BaseHullPoints = newBase };
		state.CurrentHullPoints = System.Math.Max(0, newBase - missing);
	}

	private static void ApplyBaseHullFlatModifiers(State state, PilotBattleSnapshot pilot)
	{
		var bonusStacks = pilot.CapabilityGrants.Count(grant =>
			grant.CapabilityId == EPilotCapabilityId.BaseHullBonus);
		var penaltyStacks = pilot.CapabilityGrants.Count(grant =>
			grant.CapabilityId == EPilotCapabilityId.BaseHullFlatPenalty);
		var delta =
			bonusStacks * PilotSkillPercents.MetalMaster.BaseHullBonus
			- penaltyStacks * PilotSkillPercents.WeakWelding.BaseHullPenalty;
		if (delta == 0)
			return;

		var oldBase = state.Loadout.BaseHullPoints;
		var oldCurrent = state.CurrentHullPoints;
		var newBase = System.Math.Max(0, oldBase + delta);
		var missing = System.Math.Max(0, oldBase - oldCurrent);
		state.HullHandoffBasePoints ??= oldBase;
		state.Loadout = state.Loadout with { BaseHullPoints = newBase };
		state.CurrentHullPoints = System.Math.Max(0, newBase - missing);
	}

	private static void ApplyBaseShieldFlatModifiers(State state, PilotBattleSnapshot pilot)
	{
		var bonusStacks = pilot.CapabilityGrants.Count(grant =>
			grant.CapabilityId == EPilotCapabilityId.BaseShieldBonus);
		var penaltyStacks = pilot.CapabilityGrants.Count(grant =>
			grant.CapabilityId == EPilotCapabilityId.BaseShieldPenalty);
		var deltaPerFace =
			bonusStacks * PilotSkillPercents.ShieldMaster.BaseShieldBonusPerFace
			- penaltyStacks * PilotSkillPercents.BadTechnician.BaseShieldPenaltyPerFace;
		if (deltaPerFace == 0)
			return;

		var oldBase = state.Loadout.BaseShieldPoints;
		var oldCurrent = state.CurrentShieldPoints;
		var newBase = oldBase.Clone();
		var newCurrent = oldCurrent.Clone();
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
		{
			var faceBase = oldBase[face];
			var faceCurrent = oldCurrent[face];
			var adjusted = System.Math.Max(0, faceBase + deltaPerFace);
			var missing = System.Math.Max(0, faceBase - faceCurrent);
			newBase[face] = adjusted;
			newCurrent[face] = System.Math.Max(0, adjusted - missing);
		}

		state.ShieldHandoffBasePoints = oldBase.Clone();
		state.Loadout = state.Loadout with { BaseShieldPoints = newBase };
		state.CurrentShieldPoints = newCurrent;
	}

	private static int ScalePercent(int amount, int percent) =>
		(int)System.Math.Round(amount * percent / 100m, MidpointRounding.AwayFromZero);

	public static Unit Create(
		ShipInstance ship,
		ETeam team,
		Coord position,
		ExecutionAgent<BattleWorld, ActorRuntime> executionAgent) =>
		Create(ship, team, DefaultFactionFor(team), position, executionAgent, Coord.Forward, Coord.Up);

	public static Unit Create(
		ShipInstance ship,
		ETeam team,
		Coord position,
		EBattleAgentKind agentKind) =>
		Create(
			ship,
			team,
			DefaultFactionFor(team),
			position,
			BattleAgentFactory.Create(agentKind),
			Coord.Forward,
			Coord.Up);

	public static Unit Create(
		ShipInstance ship,
		ETeam team,
		Coord position,
		EBattleAgentKind agentKind,
		Coord fore,
		Coord dorsal,
		string parentId = BattleActorIds.Rules) =>
		Create(
			ship,
			team,
			DefaultFactionFor(team),
			position,
			BattleAgentFactory.Create(agentKind),
			fore,
			dorsal,
			parentId);

	public static Unit Create(
		ShipInstance ship,
		ETeam team,
		EFaction faction,
		Coord position,
		EBattleAgentKind agentKind,
		Coord fore,
		Coord dorsal,
		string parentId = BattleActorIds.Rules) =>
		Create(
			ship,
			team,
			faction,
			position,
			BattleAgentFactory.Create(agentKind),
			fore,
			dorsal,
			parentId);

	public static Unit Create(State state, ETeam team, EBattleAgentKind agentKind) =>
		Create(state, team, DefaultFactionFor(team), agentKind);

	public static Unit Create(State state, ETeam team, EFaction faction, EBattleAgentKind agentKind) =>
		new(state, BattleAgentFactory.Create(agentKind), team, faction);

	public static Unit Create(
		ShipInstance ship,
		ETeam team,
		Coord position,
		ExecutionAgent<BattleWorld, ActorRuntime> executionAgent,
		Coord fore,
		Coord dorsal,
		string parentId = BattleActorIds.Rules) =>
		Create(ship, team, DefaultFactionFor(team), position, executionAgent, fore, dorsal, parentId);

	public static Unit Create(
		ShipInstance ship,
		ETeam team,
		EFaction faction,
		Coord position,
		ExecutionAgent<BattleWorld, ActorRuntime> executionAgent,
		Coord fore,
		Coord dorsal,
		string parentId = BattleActorIds.Rules)
	{
		var id = ResolveId(ship);
		var state = State.FromShipInstance(
			ship,
			position,
			fore,
			dorsal,
			parentId);
		return new Unit(state, executionAgent, team, faction);
	}

	public static ShipInstance ChildFromSpawnableMount(State parent, AbilityMount mount, string childId)
	{
		var installed = parent.FindInstalled(mount.Kind, mount.Facet)
			?? throw new InvalidOperationException(
				$"No '{mount.Kind}' ability installed on facet '{mount.Facet}' for actor '{parent.Id}'.");
		if (installed.Spec is not ISpawnable spawnable)
			throw new InvalidOperationException($"Installed ability '{installed.Spec.Kind}' is not spawnable.");

		var childSpec = spawnable.ChildSpec;
		return ShipInstance.FromSpec(
			childId,
			childSpec,
			childSpec.NewDefaultLoadout());
	}

	private static string ResolveId(ShipInstance ship) =>
		string.IsNullOrWhiteSpace(ship.Id)
			? TypedIdGenerator.NextId("unit")
			: ship.Id;
}
