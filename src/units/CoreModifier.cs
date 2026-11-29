namespace GrimSpace.Units;

public enum ECoreModifierKind
{
	WeaponDamageUpgradeTier,
	WeaponRangeUpgradeTier,
	ShieldFlatPoints,
	ShieldPercent,
	HullPercent,
	HeatCapacityPercent,
	HeatRecoveryPercent,
	OverdriveDamagePercent,
	WeaponDamagePercent,
	ActionPoints = 10,
	ManeuverPoints,
	HullFlatPoints,
	Initiative,
	AbilityDamageFlat,
	AbilityDamagePercent,
	LightningBeamRange,
	LightningChainCount,
	LightningChainRange,
	LightningChainFalloffReductionPercent,
	VoidBombFuelTurns,
	VoidBombBlastRadius,
	VoidBombMovementActionPoints,
	VoidBombCooldownReduction,
	SwarmHealingPercent,
	SwarmBurstRange,
	SwarmUsesPerTurn,
	RamRange,
	RamUsesPerTurn,
	RodRange,
	RodHullBreachDamagePercent,
	RodUsesPerTurn,
	TeleportRange,
	TeleportCooldownReduction,
	GoopRange,
	GoopArea,
	GoopDurationTicks,
	GoopRecoilCells,
	GoopCooldownReduction,
	ProtectionDroneDamageReductionPercent,
	ProtectionDroneDuration,
	ProtectionDroneCooldownReduction,
	ShieldRegenerationPerTurn,
	HeatGainPercent,
	AbilityHeatGainPercent,
	MovementHeatGainPercent,
	ManeuverHeatGainPercent,
}

public readonly record struct CoreModifier(ECoreModifierKind Kind, int Value)
{
	internal bool IsMountedAbilityModifier() =>
		Kind is ECoreModifierKind.AbilityDamageFlat or ECoreModifierKind.AbilityDamagePercent
			or ECoreModifierKind.AbilityHeatGainPercent
			or ECoreModifierKind.LightningBeamRange or ECoreModifierKind.LightningChainCount
			or ECoreModifierKind.LightningChainRange or ECoreModifierKind.LightningChainFalloffReductionPercent
			or ECoreModifierKind.VoidBombFuelTurns or ECoreModifierKind.VoidBombBlastRadius
			or ECoreModifierKind.VoidBombMovementActionPoints or ECoreModifierKind.VoidBombCooldownReduction
			or ECoreModifierKind.SwarmHealingPercent or ECoreModifierKind.SwarmBurstRange
			or ECoreModifierKind.SwarmUsesPerTurn
			or ECoreModifierKind.RamRange or ECoreModifierKind.RamUsesPerTurn
			or ECoreModifierKind.RodRange or ECoreModifierKind.RodHullBreachDamagePercent
			or ECoreModifierKind.RodUsesPerTurn
			or ECoreModifierKind.TeleportRange or ECoreModifierKind.TeleportCooldownReduction
			or ECoreModifierKind.GoopRange or ECoreModifierKind.GoopArea
			or ECoreModifierKind.GoopDurationTicks or ECoreModifierKind.GoopRecoilCells
			or ECoreModifierKind.GoopCooldownReduction
			or ECoreModifierKind.ProtectionDroneDamageReductionPercent
			or ECoreModifierKind.ProtectionDroneDuration or ECoreModifierKind.ProtectionDroneCooldownReduction;
}
