// Placeholder until roguelike sector map exists.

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
	public required EObjective Objective { get; init; }
	public const int DefaultGridSize = 20;
	public const int DefaultXpDifficulty = 3;
	public int XpDifficulty { get; init; } = DefaultXpDifficulty;
	public IReadOnlyList<BattleHazardSpawn> WorldHazards { get; init; } = [];
	public IReadOnlyList<Pilot> DevPilots { get; init; } = [];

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

	public static BattleEncounter DevDefault(int seed = 42)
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
		var hazards = HazardPlacement.Generate(seed, DefaultGridSize, spawns);

		return new BattleEncounter
		{
			Id = TypedIdGenerator.NextId("engagement-dev"),
			Seed = seed,
			DropContext = BattleDropContext.Default(seed),
			Spawns = spawns,
			DevPilots = pilots.All.ToArray(),
			Objective = EObjective.EliminateOpponents,
			WorldHazards = hazards,
		};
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
