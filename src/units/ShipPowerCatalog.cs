using GrimSpace.Math;
using GrimSpace.Units.Enums;

namespace GrimSpace.Units;

/// <summary>Chassis and gear tier with encounter power cost (used for budgets, intel, and salvage tier).</summary>
public readonly record struct ShipPowerLevel(EType Chassis, EShipGearTier Tier, int Power);

/// <summary>Authoritative power costs per chassis/tier. Encounter budgets spend this power.</summary>
public static class ShipPowerCatalog
{
	private static readonly ShipPowerLevel[] Levels =
	[
		new(EType.Buzz, EShipGearTier.T0, 1),
		new(EType.RepurposedMiner, EShipGearTier.T0, 3),
		new(EType.RepurposedMiner, EShipGearTier.T1, 4),
		new(EType.RepurposedMiner, EShipGearTier.T2, 6),
		new(EType.IndustrialGooper, EShipGearTier.T0, 3),
		new(EType.Gunship, EShipGearTier.T0, 3),
		new(EType.RepurposedMiner, EShipGearTier.T3, 10),
		new(EType.Carrier, EShipGearTier.T0, 11),
	];

	public static IEnumerable<ShipPowerLevel> All => Levels;

	public static IEnumerable<ShipPowerLevel> Affordable(int remainingPower) =>
		Levels.Where(level => level.Power <= remainingPower);

	public static int PowerFor(EType chassis, EShipGearTier tier)
	{
		return TryGet(chassis, tier, out var level) ? level.Power : 0;
	}

	public static bool TryGet(EType chassis, EShipGearTier tier, out ShipPowerLevel level)
	{
		foreach (var candidate in Levels)
		{
			if (candidate.Chassis == chassis && candidate.Tier == tier)
			{
				level = candidate;
				return true;
			}
		}

		level = default;
		return false;
	}

	public static ShipPowerLevel PickRandomWithinBudget(StableRandom rng, int powerBudget)
	{
		var affordable = Affordable(powerBudget).ToArray();
		if (affordable.Length == 0)
			return Levels[0];

		return affordable[(int)(rng.NextDouble() * affordable.Length)];
	}
}
