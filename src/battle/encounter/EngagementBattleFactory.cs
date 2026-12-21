using GrimSpace.Battle.Encounter.Generation;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.World;
using GrimSpace.Math;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.Battle.Encounter;

public static class EngagementBattleFactory
{
	public static BattleEncounter Create(
		Fleet[] participantFleets,
		Inventory registry,
		int seed,
		string id,
		string initiatorFleetId,
		IReadOnlyDictionary<string, PilotBattleSnapshot>? shipIdToPilotSnapshot = null,
		bool canonicalLayout = false,
		bool tutorialScriptedSpawn = false,
		IReadOnlySet<string>? playerDeployShipIds = null,
		double coreDropProgressionMultiplier = 1,
		bool allowsReinforcements = false)
	{
		ArgumentNullException.ThrowIfNull(registry);

		var spawns = DeploymentPlacement.ForEngagement(
			participantFleets,
			registry,
			seed,
			BattleEncounter.DefaultGridSize,
			initiatorFleetId,
			shipIdToPilotSnapshot,
			canonicalLayout,
			tutorialScriptedSpawn,
			playerDeployShipIds);

		BattleEngagementComposition.EnsurePlayable(spawns, id);

		ReinforcementPlan? plan = null;
		if (!tutorialScriptedSpawn && allowsReinforcements)
		{
			var enemies = participantFleets.Where(fleet => fleet.State.Faction != EFaction.Player).ToArray();
			var registrations = enemies.SelectMany(fleet => fleet.Registrations).ToDictionary(ship => ship.ShipId);
			var roster = enemies.SelectMany(fleet => fleet.Members)
				.Select(member => registrations[member.Id])
				.ToArray();
			var planSeed = StableSeedMixer.From(0).Add(id).Value;
			plan = ReinforcementPlanner.Plan(roster, unchecked((int)planSeed));
		}

		var reserveIds = plan?.Waves.SelectMany(wave => wave).ToHashSet(StringComparer.Ordinal);
		var openingSpawns = reserveIds is { Count: > 0 }
			? spawns.Where(spawn => !reserveIds.Contains(spawn.Ship.Id)).ToArray()
			: (IReadOnlyList<BattleSpawn>)spawns;
		IReadOnlyList<BattleHazardSpawn> hazards = tutorialScriptedSpawn
			? []
			: HazardPlacement.Generate(seed, BattleEncounter.DefaultGridSize, openingSpawns);
		return new BattleEncounter
		{
			Id = id,
			Seed = seed,
			DropContext = new BattleDropContext(seed, coreDropProgressionMultiplier, tutorialScriptedSpawn),
			Spawns = spawns,
			ReinforcementPlan = plan,
			ReinforcementWaves = plan is null
				? []
				: DeploymentPlacement.ForReinforcements(spawns, plan, hazards, seed, BattleEncounter.DefaultGridSize),
			Objective = EObjective.EliminateOpponents,
			WorldHazards = hazards,
		};
	}
}
