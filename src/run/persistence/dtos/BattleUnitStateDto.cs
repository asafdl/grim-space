using GrimSpace.Battle;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Loadouts.Abilities;
namespace GrimSpace.Run.Persistence;

public sealed record BattleUnitStateDto(
	ShipPersistenceDto Ship,
	Coord Position,
	Coord Fore,
	Coord Dorsal,
	Coord Starboard,
	int CurrentActionPoints,
	int FuelRemaining,
	string ParentId,
	int BaseAp,
	VoidBombProjectile? Projectile,
	IReadOnlyList<MountRuntimeDto> MountRuntime,
	int CurrentManeuverPoints,
	int BaseMp,
	int Initiative,
	IReadOnlyList<BattleStatusDto> Statuses,
	bool ShieldsUpUsedThisTurn,
	int OverchargeEnginesCooldownRemaining,
	int MarkWeakspotCooldownRemaining,
	bool ShieldBraceUsedThisTurn,
	bool HeatVentsUsedThisTurn,
	int DefensiveManeuversMpUsed,
	int ShieldDynamoGrantedPerFace,
	int Heat,
	int? HeatCapacity,
	int HeatClearPerTurn,
	decimal PilotAbilityHeatCost,
	bool Overdrive,
	bool Overheat,
	int ShieldRegenerationPerTurn,
	decimal HeatPerActionPoint,
	decimal HeatPerManeuverPoint,
	IReadOnlyList<BattleAbilityHeatDto> AbilityHeatCosts,
	int? HullHandoffBasePoints = null,
	FaceShieldDto? ShieldHandoffBasePoints = null,
	IReadOnlyList<string>? CryoPlumesCooledThisTurn = null,
	int? WeaponDamagePercent = null,
	int? OverdriveDamageBonusPercent = null);

public sealed record BattleAbilityHeatDto(
	EAbilityKind Kind,
	ESpatialOrientation MountedOn,
	decimal HeatGenerated,
	int HeatCost);
