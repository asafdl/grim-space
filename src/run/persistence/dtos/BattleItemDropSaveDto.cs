using GrimSpace.Math.Grid;

namespace GrimSpace.Run.Persistence;

public sealed record BattleItemDropSaveDto(
	string TargetId,
	CoreItemPersistenceDto Item,
	Coord DeathPosition,
	bool UsedTutorialGuarantee);
