using GrimSpace.Battle.Effects;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Defenses;

namespace GrimSpace.Battle.Objectives;

public sealed record UnitStateHandoff(
	string Id,
	EType Chassis,
	int CurrentHullPoints,
	FaceShieldPoints CurrentShieldPoints,
	EShipGearTier GearTier = EShipGearTier.T0);

public sealed record BattleOutcome
{
	public static IReadOnlyDictionary<string, int> EmptyPerformancePoints { get; } =
		new Dictionary<string, int>(StringComparer.Ordinal);

	public string BattleId { get; }
	public EBattleResult Result { get; }
	public IReadOnlyList<UnitStateHandoff> StateHandoffs { get; }
	public IReadOnlyDictionary<string, int> PerformancePointsByUnitId { get; }
	public IReadOnlyList<BattleItemDropFact> PendingItemDrops { get; }

	public BattleOutcome(
		string BattleId,
		EBattleResult Result,
		IReadOnlyList<UnitStateHandoff> StateHandoffs,
		IReadOnlyDictionary<string, int> PerformancePointsByUnitId = null!,
		IReadOnlyList<BattleItemDropFact>? PendingItemDrops = null)
	{
		this.BattleId = BattleId;
		this.Result = Result;
		this.StateHandoffs = StateHandoffs;
		this.PerformancePointsByUnitId = PerformancePointsByUnitId;
		this.PendingItemDrops = Result == EBattleResult.Win
			? Array.AsReadOnly((PendingItemDrops ?? []).ToArray())
			: Array.Empty<BattleItemDropFact>();
	}

	public BattleOutcome(
		string BattleId,
		EBattleResult Result,
		IReadOnlyList<UnitStateHandoff> StateHandoffs)
		: this(BattleId, Result, StateHandoffs, EmptyPerformancePoints, [])
	{
	}
}
