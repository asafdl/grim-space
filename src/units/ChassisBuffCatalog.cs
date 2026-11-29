using GrimSpace.Math.Grid;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Specs;

namespace GrimSpace.Units;

public enum EChassisBuffOffer
{
	ShieldFlat,
	ShieldPercent,
	HullPercent,
	HeatCapacity,
	HeatRecovery,
	OverdriveDamage,
	WeaponDamage,
	ShieldFlatHeavy,
	ShieldPercentHeavy,
	HullPercentHeavy,
	HeatCapacityHeavy,
	HeatRecoveryHeavy,
	OverdriveDamageHeavy,
	WeaponDamageHeavy,
	WeaponRange,
	ManeuverPoint,
	ActionPoint,
	WeaponRangeHeat,
	ManeuverPointHeat,
	ActionPointHeat,
}

internal readonly record struct LegacyChassisBuffTotals(
	int ShieldFlat,
	PercentStack ShieldPercent,
	PercentStack HullPercent,
	PercentStack HeatCapacityPercent,
	PercentStack HeatRecoveryPercent,
	PercentStack OverdrivePoints,
	PercentStack WeaponDamagePercent,
	int RangeSteps,
	int CurrentActionPoints,
	int CurrentManeuverPoints);

internal static class ChassisBuffCatalog
{
	public const int StandardNetCost = 2;
	public const int StrongNetCost = 4;
	public static readonly EChassisBuffOffer[] All = Enum.GetValues<EChassisBuffOffer>();

	public static int NetCostOf(EChassisBuffOffer offer) =>
		offer is EChassisBuffOffer.WeaponRange
			or EChassisBuffOffer.ManeuverPoint
			or EChassisBuffOffer.ActionPoint
			? StrongNetCost
			: StandardNetCost;

	public static bool IsOnce(EChassisBuffOffer offer) =>
		offer is EChassisBuffOffer.WeaponRange
			or EChassisBuffOffer.ManeuverPoint
			or EChassisBuffOffer.ActionPoint
			or EChassisBuffOffer.WeaponRangeHeat
			or EChassisBuffOffer.ManeuverPointHeat
			or EChassisBuffOffer.ActionPointHeat;

	public static bool TouchesHeat(EChassisBuffOffer offer) =>
		offer is EChassisBuffOffer.HeatCapacity
			or EChassisBuffOffer.HeatRecovery
			or EChassisBuffOffer.OverdriveDamage
			or EChassisBuffOffer.ShieldFlatHeavy
			or EChassisBuffOffer.ShieldPercentHeavy
			or EChassisBuffOffer.HullPercentHeavy
			or EChassisBuffOffer.HeatCapacityHeavy
			or EChassisBuffOffer.HeatRecoveryHeavy
			or EChassisBuffOffer.OverdriveDamageHeavy
			or EChassisBuffOffer.WeaponDamageHeavy
			or EChassisBuffOffer.WeaponRangeHeat
			or EChassisBuffOffer.ManeuverPointHeat
			or EChassisBuffOffer.ActionPointHeat;

	public static bool GrantsRange(EChassisBuffOffer offer) =>
		offer is EChassisBuffOffer.WeaponRange or EChassisBuffOffer.WeaponRangeHeat;

	public static bool IsAvailable(
		EChassisBuffOffer offer,
		ShipSpec spec,
		ShipLoadout loadout,
		IReadOnlySet<EChassisBuffOffer> takenOnce,
		int rangeStepsTaken)
	{
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(loadout);
		ArgumentNullException.ThrowIfNull(takenOnce);
		if (IsOnce(offer) && takenOnce.Contains(offer))
			return false;
		if (TouchesHeat(offer) && !spec.Heat.Participates)
			return false;
		if (GrantsRange(offer) && !HasRangeRoom(loadout, rangeStepsTaken))
			return false;
		return true;
	}

	public static LegacyChassisBuffTotals Sum(IReadOnlyList<EChassisBuffOffer>? offers)
	{
		var shieldFlat = 0;
		var shieldPercent = new PercentStack();
		var hullPercent = new PercentStack();
		var heatCapacityPercent = new PercentStack();
		var heatRecoveryPercent = new PercentStack();
		var overdrivePoints = new PercentStack();
		var weaponDamagePercent = new PercentStack();
		var rangeSteps = 0;
		var actionPoints = 0;
		var maneuverPoints = 0;
		if (offers is null)
			return new LegacyChassisBuffTotals();

		foreach (var offer in offers)
		{
			switch (offer)
			{
				case EChassisBuffOffer.ShieldFlat:
					shieldFlat += 30;
					break;
				case EChassisBuffOffer.ShieldPercent:
					shieldPercent = shieldPercent.Add(15);
					break;
				case EChassisBuffOffer.HullPercent:
					hullPercent = hullPercent.Add(15);
					break;
				case EChassisBuffOffer.HeatCapacity:
					heatCapacityPercent = heatCapacityPercent.Add(20);
					break;
				case EChassisBuffOffer.HeatRecovery:
					heatRecoveryPercent = heatRecoveryPercent.Add(20);
					break;
				case EChassisBuffOffer.OverdriveDamage:
					overdrivePoints = overdrivePoints.Add(20);
					break;
				case EChassisBuffOffer.WeaponDamage:
					weaponDamagePercent = weaponDamagePercent.Add(20);
					break;
				case EChassisBuffOffer.ShieldFlatHeavy:
					shieldFlat += 80;
					heatCapacityPercent = heatCapacityPercent.Add(-15);
					break;
				case EChassisBuffOffer.ShieldPercentHeavy:
					shieldPercent = shieldPercent.Add(40);
					heatRecoveryPercent = heatRecoveryPercent.Add(-15);
					break;
				case EChassisBuffOffer.HullPercentHeavy:
					hullPercent = hullPercent.Add(40);
					heatCapacityPercent = heatCapacityPercent.Add(-15);
					break;
				case EChassisBuffOffer.HeatCapacityHeavy:
					heatCapacityPercent = heatCapacityPercent.Add(50);
					shieldPercent = shieldPercent.Add(-15);
					break;
				case EChassisBuffOffer.HeatRecoveryHeavy:
					heatRecoveryPercent = heatRecoveryPercent.Add(50);
					hullPercent = hullPercent.Add(-15);
					break;
				case EChassisBuffOffer.OverdriveDamageHeavy:
					overdrivePoints = overdrivePoints.Add(50);
					weaponDamagePercent = weaponDamagePercent.Add(-15);
					break;
				case EChassisBuffOffer.WeaponDamageHeavy:
					weaponDamagePercent = weaponDamagePercent.Add(50);
					heatCapacityPercent = heatCapacityPercent.Add(-15);
					break;
				case EChassisBuffOffer.WeaponRange:
					rangeSteps += 1;
					break;
				case EChassisBuffOffer.ManeuverPoint:
					maneuverPoints += 1;
					break;
				case EChassisBuffOffer.ActionPoint:
					actionPoints += 1;
					break;
				case EChassisBuffOffer.WeaponRangeHeat:
					rangeSteps += 1;
					heatCapacityPercent = heatCapacityPercent.Add(-10);
					break;
				case EChassisBuffOffer.ManeuverPointHeat:
					maneuverPoints += 1;
					heatCapacityPercent = heatCapacityPercent.Add(-10);
					break;
				case EChassisBuffOffer.ActionPointHeat:
					actionPoints += 1;
					heatCapacityPercent = heatCapacityPercent.Add(-10);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(offers), offer, null);
			}
		}

		return new LegacyChassisBuffTotals(
			shieldFlat,
			shieldPercent,
			hullPercent,
			heatCapacityPercent,
			heatRecoveryPercent,
			overdrivePoints,
			weaponDamagePercent,
			rangeSteps,
			actionPoints,
			maneuverPoints);
	}

	public static (int WeaponDamagePercent, int OverdriveDamageBonusPercent) DamageBonuses(
		IReadOnlyList<EChassisBuffOffer>? offers)
	{
		var totals = Sum(offers);
		return (
			totals.WeaponDamagePercent.ToPercent(),
			ShipLoadout.BaselineOverdriveDamageBonusPercent + totals.OverdrivePoints.ToPercent());
	}

	public static ShipLoadout Apply(
		ShipSpec spec,
		ShipLoadout baseline,
		IReadOnlyList<EChassisBuffOffer> offers)
	{
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(baseline);
		ArgumentNullException.ThrowIfNull(offers);
		return ApplyTotals(spec, baseline, Sum(offers), offers);
	}

	private static ShipLoadout ApplyTotals(
		ShipSpec spec,
		ShipLoadout baseline,
		LegacyChassisBuffTotals totals,
		IReadOnlyList<EChassisBuffOffer> buffs)
	{
		var shields = baseline.BaseShieldPoints.Clone();
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
			shields[face] = System.Math.Max(
				0,
				totals.ShieldPercent.Scale(shields[face] + totals.ShieldFlat));

		var hull = System.Math.Max(0, totals.HullPercent.Scale(baseline.BaseHullPoints));
		return ShipLoadout.Create(
			spec,
			hull,
			shields,
			ApplyRange(baseline.InstalledAbilities, totals.RangeSteps),
			baseline.ShieldUpgradeTiers,
			baseline.HullUpgradeTier,
			buffs) with
		{
			WeaponDamagePercent = totals.WeaponDamagePercent.ToPercent(),
			OverdriveDamageBonusPercent = ShipLoadout.BaselineOverdriveDamageBonusPercent
				+ totals.OverdrivePoints.ToPercent(),
		};
	}

	public static int Scale(int amount, int percent) =>
		(int)System.Math.Round(amount * percent / 100m, MidpointRounding.AwayFromZero);

	private static bool HasRangeRoom(ShipLoadout loadout, int stepsTaken)
	{
		foreach (var ability in loadout.InstalledAbilities)
		{
			if (ability.RangeUpgradeTier + stepsTaken < ability.Spec.MaxRangeUpgrades)
				return true;
		}

		return false;
	}

	private static IReadOnlyList<InstalledAbility> ApplyRange(
		IReadOnlyList<InstalledAbility> abilities,
		int steps)
	{
		if (steps <= 0)
			return abilities.ToArray();

		return abilities.Select(ability =>
		{
			var room = ability.Spec.MaxRangeUpgrades - ability.RangeUpgradeTier;
			var grant = System.Math.Min(steps, System.Math.Max(0, room));
			return grant == 0
				? ability
				: ability.WithRangeUpgradeTier(ability.RangeUpgradeTier + grant);
		}).ToArray();
	}
}
