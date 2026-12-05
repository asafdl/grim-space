using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Run.Items;

public readonly record struct CoreModifierRoll(ECoreModifierKind Kind, int Weight);

public static class CoreModifierCatalog
{
	// Provisional weights and bands; balance and progression gating are not yet designed.
	private static readonly IReadOnlyDictionary<ECoreKind, IReadOnlyList<CoreModifierRoll>> RollableByCore =
		new Dictionary<ECoreKind, IReadOnlyList<CoreModifierRoll>>
		{
			[ECoreKind.Weapon] = Array.AsReadOnly<CoreModifierRoll>(
			[
				new(ECoreModifierKind.AbilityDamageFlat, 10),
				new(ECoreModifierKind.AbilityDamagePercent, 10),
				new(ECoreModifierKind.AbilityHeatGainPercent, 10),
				new(ECoreModifierKind.HeatGainPercent, 5),
				new(ECoreModifierKind.WeaponDamagePercent, 5),
				new(ECoreModifierKind.OverdriveDamagePercent, 5),
				new(ECoreModifierKind.Initiative, 10),
			]),
			[ECoreKind.Shield] = Array.AsReadOnly<CoreModifierRoll>(
			[
				new(ECoreModifierKind.ShieldFlatPoints, 10),
				new(ECoreModifierKind.ShieldPercent, 10),
				new(ECoreModifierKind.HullFlatPoints, 10),
				new(ECoreModifierKind.HullPercent, 10),
				new(ECoreModifierKind.HeatCapacityPercent, 5),
				new(ECoreModifierKind.ShieldRegenerationPerTurn, 5),
			]),
			[ECoreKind.Generator] = Array.AsReadOnly<CoreModifierRoll>(
			[
				new(ECoreModifierKind.HullPercent, 5),
				new(ECoreModifierKind.ShieldPercent, 5),
				new(ECoreModifierKind.HeatCapacityPercent, 10),
				new(ECoreModifierKind.OverdriveDamagePercent, 5),
				new(ECoreModifierKind.WeaponDamagePercent, 5),
				new(ECoreModifierKind.ActionPoints, 5),
				new(ECoreModifierKind.ManeuverPoints, 5),
				new(ECoreModifierKind.Initiative, 10),
				new(ECoreModifierKind.ShieldRegenerationPerTurn, 5),
				new(ECoreModifierKind.HeatGainPercent, 10),
				new(ECoreModifierKind.MovementHeatGainPercent, 10),
				new(ECoreModifierKind.ManeuverHeatGainPercent, 10),
			]),
		};

	public static IReadOnlyList<CoreModifierRoll> RollableModifiersFor(ECoreKind kind) =>
		RollableByCore.TryGetValue(kind, out var modifiers)
			? modifiers
			: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);

	public static IReadOnlyList<CoreModifierRoll> RollableWeaponModifiersFor(EAbilityKind ability)
	{
		if (!Enum.IsDefined(ability))
			throw new ArgumentOutOfRangeException(nameof(ability), ability, null);

		CoreModifierRoll[] matched = ability switch
		{
			EAbilityKind.LightningCannon =>
			[
				new(ECoreModifierKind.LightningBeamRange, 5),
				new(ECoreModifierKind.LightningChainCount, 5),
				new(ECoreModifierKind.LightningChainRange, 5),
				new(ECoreModifierKind.LightningChainFalloffReductionPercent, 5),
			],
			EAbilityKind.VoidBombLauncher =>
			[
				new(ECoreModifierKind.VoidBombFuelTurns, 5),
				new(ECoreModifierKind.VoidBombBlastRadius, 5),
				new(ECoreModifierKind.VoidBombMovementActionPoints, 5),
				new(ECoreModifierKind.VoidBombHeatCostReductionPercent, 5),
			],
			EAbilityKind.ScrapDroneSwarm =>
			[
				new(ECoreModifierKind.SwarmHealingPercent, 5),
				new(ECoreModifierKind.SwarmBurstRange, 5),
				new(ECoreModifierKind.SwarmUsesPerTurn, 5),
			],
			EAbilityKind.Ram =>
			[
				new(ECoreModifierKind.RamRange, 5),
				new(ECoreModifierKind.RamUsesPerTurn, 5),
			],
			EAbilityKind.HighVelocityRod =>
			[
				new(ECoreModifierKind.RodRange, 5),
				new(ECoreModifierKind.RodHullBreachDamagePercent, 5),
				new(ECoreModifierKind.RodUsesPerTurn, 5),
			],
			EAbilityKind.RoadsWeDontNeedRoads =>
			[
				new(ECoreModifierKind.TeleportRange, 5),
				new(ECoreModifierKind.TeleportHeatCostReductionPercent, 5),
			],
			EAbilityKind.GoopGun =>
			[
				new(ECoreModifierKind.GoopRange, 5),
				new(ECoreModifierKind.GoopArea, 5),
				new(ECoreModifierKind.GoopDurationTicks, 5),
				new(ECoreModifierKind.GoopRecoilCells, 5),
				new(ECoreModifierKind.GoopHeatCostReductionPercent, 5),
			],
			EAbilityKind.ProtectionDrone =>
			[
				new(ECoreModifierKind.ProtectionDroneDamageReductionPercent, 5),
				new(ECoreModifierKind.ProtectionDroneDuration, 5),
				new(ECoreModifierKind.ProtectionDroneHeatCostReductionPercent, 5),
			],
			_ => [],
		};
		var weapon = RollableModifiersFor(ECoreKind.Weapon);
		if (ability is EAbilityKind.VoidBombLauncher
			or EAbilityKind.MinerBay
			or EAbilityKind.GoopGun
			or EAbilityKind.RoadsWeDontNeedRoads
			or EAbilityKind.ProtectionDrone)
		{
			weapon = weapon
				.Where(roll => roll.Kind != ECoreModifierKind.AbilityHeatGainPercent)
				.ToArray();
		}

		return Array.AsReadOnly(weapon.Concat(matched).ToArray());
	}

	public static (int Minimum, int Maximum) ValueBandFor(ECoreModifierKind kind) =>
		kind switch
		{
			ECoreModifierKind.ShieldFlatPoints or ECoreModifierKind.HullFlatPoints
				or ECoreModifierKind.AbilityDamageFlat => (10, 50),
			ECoreModifierKind.ShieldPercent or ECoreModifierKind.HullPercent
				or ECoreModifierKind.HeatCapacityPercent
				or ECoreModifierKind.OverdriveDamagePercent or ECoreModifierKind.WeaponDamagePercent
				or ECoreModifierKind.AbilityDamagePercent or ECoreModifierKind.SwarmHealingPercent
				or ECoreModifierKind.LightningChainFalloffReductionPercent
				or ECoreModifierKind.ProtectionDroneDamageReductionPercent
				or ECoreModifierKind.VoidBombHeatCostReductionPercent
				or ECoreModifierKind.TeleportHeatCostReductionPercent
				or ECoreModifierKind.GoopHeatCostReductionPercent
				or ECoreModifierKind.ProtectionDroneHeatCostReductionPercent
				or ECoreModifierKind.HeatGainPercent or ECoreModifierKind.AbilityHeatGainPercent
				or ECoreModifierKind.MovementHeatGainPercent or ECoreModifierKind.ManeuverHeatGainPercent => (5, 25),
			ECoreModifierKind.Initiative => (1, 5),
			ECoreModifierKind.ShieldRegenerationPerTurn => (5, 15),
			ECoreModifierKind.RodHullBreachDamagePercent => (10, 50),
			ECoreModifierKind.ActionPoints or ECoreModifierKind.ManeuverPoints
				or ECoreModifierKind.LightningBeamRange or ECoreModifierKind.LightningChainCount
				or ECoreModifierKind.LightningChainRange or ECoreModifierKind.VoidBombFuelTurns
				or ECoreModifierKind.VoidBombBlastRadius or ECoreModifierKind.VoidBombMovementActionPoints
				or ECoreModifierKind.SwarmBurstRange
				or ECoreModifierKind.SwarmUsesPerTurn or ECoreModifierKind.RamRange
				or ECoreModifierKind.RamUsesPerTurn or ECoreModifierKind.RodRange
				or ECoreModifierKind.RodUsesPerTurn or ECoreModifierKind.TeleportRange
				or ECoreModifierKind.GoopRange
				or ECoreModifierKind.GoopArea or ECoreModifierKind.GoopDurationTicks
				or ECoreModifierKind.GoopRecoilCells
				or ECoreModifierKind.ProtectionDroneDuration => (1, 2),
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "modifier has no rollable value band."),
		};
}
