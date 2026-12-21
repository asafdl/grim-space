// Placeholder until roguelike sector map exists.

using System.Collections.Immutable;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Encounter.Generation;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.PilotCapabilities;
using GrimSpace.Battle.World;
using GrimSpace.Core.Ids;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.Factions;

namespace GrimSpace.Battle.Encounter;

public sealed class BattleEncounter
{
	public required int Seed { get; init; }
	public BattleDropContext? DropContext { get; init; }

	public required string Id { get; init; }
	public required IReadOnlyList<BattleSpawn> Spawns { get; init; }
	public ReinforcementPlan? ReinforcementPlan { get; init; }
	public IReadOnlyList<BattleReinforcementWave> ReinforcementWaves { get; init; } = [];
	public required EObjective Objective { get; init; }
	public const int DefaultGridSize = 20;
	public const int DefaultXpDifficulty = 3;
	public int XpDifficulty { get; init; } = DefaultXpDifficulty;
	public IReadOnlyList<BattleHazardSpawn> WorldHazards { get; init; } = [];
	public IReadOnlyList<Pilot> DevPilots { get; init; } = [];

	internal ImmutableArray<PendingReinforcementWave> BindReinforcements(IEnumerable<BattleReinforcementWave> waves)
	{
		var spawnsById = Spawns.ToDictionary(spawn => spawn.Ship.Id, StringComparer.Ordinal);
		return [.. waves.Select(wave => new PendingReinforcementWave(
			wave, [.. wave.Arrivals.Select(arrival => spawnsById[arrival.ShipId])]))];
	}

	private static readonly EType[] DevPlayerChassis =
	[
		EType.Fighter,
		EType.RepurposedMiner,
		EType.IndustrialGooper,
		EType.Rogue,
	];

	private static readonly EType[] DevEnemyChassis =
	[
		EType.Fighter,
		EType.Carrier,
		EType.IndustrialGooper,
	];

	public static BattleEncounter DevDefault(int seed = 42, bool asteroidTerrain = false, bool reinforcements = false)
	{
		var playerAnchor = new BattleSpawn
		{
			Ship = ShipInstance.FromCatalog($"fighter-dev-{seed}", EType.Fighter),
			Team = ETeam.Player,
			Faction = EFaction.Player,
			Position = new Coord(4, 10, 10),
			Fore = new Coord(1, 0, 0),
			Dorsal = Coord.Up,
			ExecutionAgent = new UserExecutionAgent(),
		};
		var enemyAnchor = new BattleSpawn
		{
			Ship = ShipInstance.FromCatalog($"fighter-enemy-dev-{seed}", EType.Fighter),
			Team = ETeam.Enemy,
			Faction = EFaction.TheOptimality,
			Position = new Coord(15, 10, 10),
			Fore = new Coord(-1, 0, 0),
			Dorsal = Coord.Up,
			ExecutionAgent = new AiController(),
		};

		var pilots = new RunPilotRegistry();
		var playerSpawns = DevClassFormation(seed, playerSide: true, playerAnchor, DevPlayerChassis, pilots);
		var enemySpawns = DevClassFormation(seed, playerSide: false, enemyAnchor, DevEnemyChassis);
		var spawns = playerSpawns.Concat(enemySpawns).ToArray();
		var hazards = HazardPlacement.Generate(
			seed, DefaultGridSize, spawns,
			fixedAsteroids: asteroidTerrain ? CreateDevAsteroidTerrain() : null);
		ReinforcementPlan? plan = null;
		if (reinforcements)
		{
			var reserves = enemySpawns.Select(spawn =>
			{
				var ship = ShipInstance.FromCatalog($"{spawn.Ship.Id}-reserve", spawn.Ship.Spec.Chassis);
				return new BattleSpawn
				{
					Ship = ship,
					Pilot = DevFullySkilledPilot(ship.Id, ship.Spec.ClassId),
					Team = spawn.Team,
					Faction = spawn.Faction,
					Position = spawn.Position + Coord.Up * 4,
					Fore = spawn.Fore,
					Dorsal = spawn.Dorsal,
					ExecutionAgent = new AiController(),
				};
			}).ToArray();
			plan = new ReinforcementPlan(
				enemySpawns.Select(spawn => spawn.Ship.Id).ToArray(),
				[reserves.Select(spawn => spawn.Ship.Id).ToArray()]);
			spawns = [.. spawns, .. reserves];
		}

		return new BattleEncounter
		{
			Id = TypedIdGenerator.NextId("engagement-dev"),
			Seed = seed,
			DropContext = BattleDropContext.Default(seed),
			Spawns = spawns,
			ReinforcementPlan = plan,
			ReinforcementWaves = plan is null
				? []
				: DeploymentPlacement.ForReinforcements(spawns, plan, hazards, seed, DefaultGridSize),
			DevPilots = pilots.All.ToArray(),
			Objective = EObjective.EliminateOpponents,
			WorldHazards = hazards,
		};
	}

	private static IReadOnlyList<BattleHazardSpawn> CreateDevAsteroidTerrain()
	{
		return
		[
			Rock(new Coord(0, 0, 0), new Coord(9, 7, 8)),
			Rock(new Coord(10, 1, 11), new Coord(18, 7, 19)),
			Rock(new Coord(7, 13, 1), new Coord(14, 19, 9)),
			Rock(new Coord(8, 13, 12), new Coord(18, 18, 19)),
			Rock(new Coord(0, 0, 11), new Coord(6, 6, 17)),
			Rock(new Coord(12, 0, 1), new Coord(19, 6, 8)),
			Rock(new Coord(0, 14, 0), new Coord(5, 19, 6)),
			Rock(new Coord(0, 14, 14), new Coord(5, 19, 19)),
			Rock(new Coord(16, 13, 0), new Coord(19, 18, 5)),
			Rock(new Coord(7, 8, 0), new Coord(12, 12, 5)),
			Rock(new Coord(7, 8, 15), new Coord(12, 12, 19)),
			Rock(new Coord(8, 8, 6), new Coord(11, 12, 8)),
			Rock(new Coord(16, 14, 7), new Coord(19, 19, 11)),
		];

		static BattleHazardSpawn Rock(Coord min, Coord max)
		{
			var cells = new HashSet<Coord>();
			for (var x = min.X; x <= max.X; x++)
			for (var y = min.Y; y <= max.Y; y++)
			for (var z = min.Z; z <= max.Z; z++)
				cells.Add(new Coord(x, y, z));
			return new BattleHazardSpawn
			{
				Origin = new Coord(
					(min.X + max.X) / 2,
					(min.Y + max.Y) / 2,
					(min.Z + max.Z) / 2),
				Cells = cells,
			};
		}
	}

	private static BattleSpawn[] DevClassFormation(
		int seed,
		bool playerSide,
		BattleSpawn anchor,
		EType[] chassisList,
		RunPilotRegistry? pilots = null)
	{
		var rng = new Random(seed);
		var lateral = Coord.Cross(anchor.Dorsal, anchor.Fore);
		if (lateral == Coord.Zero)
			lateral = new Coord(0, 1, 0);

		var offsets = new[]
		{
			Coord.Zero,
			lateral * 4,
			lateral * -4,
			anchor.Dorsal * 4,
		};

		var side = playerSide ? "dev" : "enemy-dev";
		var spawns = new BattleSpawn[chassisList.Length];
		for (var index = 0; index < chassisList.Length; index++)
		{
			var chassis = chassisList[index];
			var id = index == 0
				? anchor.Ship.Id
				: $"{UnitTypeSlug.For(chassis)}-{side}-{seed}";
			var ship = index == 0
				? anchor.Ship
				: ShipInstance.FromCatalog(id, chassis);

			var pilotSnapshot = DevFullySkilledPilot(ship.Id, ship.Spec.ClassId);
			if (pilots is not null && ship.Spec.ClassId != EOperatorClassId.Unclassified)
			{
				var backgroundId = PilotBackgroundCatalog.Roll(rng).Id;
				var (name, nickname) = (
					RobotNameCatalog.Roll(rng),
					PilotNicknameCatalog.Roll(backgroundId, [], rng));
				var profile = new PilotRecruitProfile(
					name,
					Pilot.RollRecruitPortraitId(rng),
					backgroundId,
					learnedSkills: PilotSkillCatalog.IdsForOperatorClass(ship.Spec.ClassId),
					classId: ship.Spec.ClassId,
					nickname: nickname);
				var pilot = Pilot.FromRecruitProfile(ship.Id, profile);
				pilots.Register(pilot);
				pilotSnapshot = new PilotBattleSnapshot(
					pilot.Id,
					pilots.QueryCapabilitiesForShip(
						ship.Id,
						BattlePilotCapabilities.Supports),
					pilot.PortraitId);
			}

			spawns[index] = new BattleSpawn
			{
				Ship = ship,
				Pilot = pilotSnapshot,
				Team = playerSide ? ETeam.Player : ETeam.Enemy,
				Faction = playerSide ? EFaction.Player : EFaction.TheOptimality,
				Position = anchor.Position + offsets[index],
				Fore = anchor.Fore,
				Dorsal = anchor.Dorsal,
				ExecutionAgent = playerSide
					? new UserExecutionAgent()
					: new AiController(),
			};
		}

		return spawns;
	}

	private static PilotBattleSnapshot? DevFullySkilledPilot(string shipId, EOperatorClassId classId) =>
		classId == EOperatorClassId.Unclassified
			? null
			: PilotBattleSnapshot.FromSkills(
				$"pilot-{shipId}",
				PilotSkillCatalog.IdsForOperatorClass(classId));
}
