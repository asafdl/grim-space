using GrimSpace.Battle;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.World;
using GrimSpace.Math.Grid;

namespace GrimSpace.Run.Persistence;

public sealed record BattleWorldSaveDto(
	string BattleId,
	EObjective Objective,
	int GridWidth,
	int GridHeight,
	int GridDepth,
	IReadOnlyList<Coord> BlockedCells,
	IReadOnlyList<string> EngagedShipIds,
	EBattleResult BattleResult,
	IReadOnlyList<BattleUnitSaveDto> Units,
	IReadOnlyList<HazardSaveDto> Hazards,
	TimelineSnapshotDto Timeline,
	BattleDropContext? DropContext = null,
	IReadOnlyList<BattleItemDropSaveDto>? PendingItemDrops = null,
	IReadOnlyList<int>? PendingReinforcementWaveIds = null);
