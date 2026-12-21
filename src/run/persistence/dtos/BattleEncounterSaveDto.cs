using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.World;

namespace GrimSpace.Run.Persistence;

public sealed record BattleEncounterSaveDto(
	int Seed,
	string Id,
	EObjective Objective,
	int XpDifficulty,
	IReadOnlyList<BattleEncounterSpawnDto> Spawns,
	IReadOnlyList<BattleEncounterHazardDto> Hazards,
	BattleDropContext? DropContext = null,
	IReadOnlyList<BattleReinforcementWave>? ReinforcementWaves = null);
