using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;

namespace GrimSpace.Battle.Effects;

public readonly record struct BattleItemDropFact(
	string TargetId,
	CoreItem Item,
	Coord DeathPosition,
	bool UsedTutorialGuarantee);
