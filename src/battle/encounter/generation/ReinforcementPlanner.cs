using GrimSpace.Math;
using GrimSpace.Units;

namespace GrimSpace.Battle.Encounter.Generation;

public sealed record ReinforcementPlan(
	IReadOnlyList<string> Opening,
	IReadOnlyList<IReadOnlyList<string>> Waves);

public static class ReinforcementPlanner
{
	private const int UnsplitPower = 12;
	private const int MinimumOpeningShips = 2;

	public static ReinforcementPlan Plan(IReadOnlyList<ShipSpawnDeclaration> enemies, int seed)
	{
		var power = enemies.ToDictionary(e => e.ShipId, ShipPower);
		var total = power.Values.Sum();
		var ships = enemies.Select(e => e.ShipId).ToArray();
		if (total <= UnsplitPower || ships.Length <= MinimumOpeningShips)
			return new(ships, []);

		var shuffled = ships.ToArray();
		var rng = new StableRandom(unchecked((ulong)seed));
		rng.Shuffle(shuffled);
		return FindDeployment(shuffled, power, total) ?? new ReinforcementPlan(ships, []);
	}

	private static int ShipPower(ShipSpawnDeclaration ship) =>
		ShipPowerCatalog.TryGet(ship.Chassis, ship.GearTier, out var level)
			? level.Power
			: throw new ArgumentException($"Missing power for {ship.Chassis}/{ship.GearTier}.", nameof(ship));

	private static IEnumerable<(int First, int Second)> CandidateWavePowers(int total)
	{
		var minReserve = (25 * total + 99) / 100;
		var maxReserve = 40 * total / 100;
		var minWave = (12 * total + 99) / 100;
		var maxWave = 30 * total / 100;
		for (var reserve = minReserve; reserve <= maxReserve; reserve++)
		{
			if (reserve <= maxWave)
				yield return (reserve, 0);

			for (var smaller = reserve / 2; smaller >= minWave && reserve - smaller <= maxWave; smaller--)
				yield return (reserve - smaller, smaller);
		}
	}

	private static ReinforcementPlan? FindDeployment(
		string[] ships, IReadOnlyDictionary<string, int> power, int total)
	{
		var first = new List<string>();
		var second = new List<string>();
		var failed = new HashSet<(int Index, int First, int Second, int OpeningNeeded)>();

		foreach (var (firstPower, secondPower) in CandidateWavePowers(total))
		{
			if (!TryAssignShips(0, firstPower, secondPower, MinimumOpeningShips))
				continue;

			var opening = ships.Except(first).Except(second).ToArray();
			return new ReinforcementPlan(opening, second.Count == 0 ? [first] : [first, second]);
		}
		return null;

		bool TryAssignShips(int index, int firstNeeded, int secondNeeded, int openingNeeded)
		{
			if (ships.Length - index < openingNeeded)
				return false;
			if (firstNeeded == 0 && secondNeeded == 0)
				return true;
			var state = (index, firstNeeded, secondNeeded, openingNeeded);
			if (index == ships.Length || failed.Contains(state))
				return false;

			var id = ships[index];
			var cost = power[id];
			if (cost <= firstNeeded && TryAssignShips(index + 1, firstNeeded - cost, secondNeeded, openingNeeded))
			{
				first.Add(id);
				return true;
			}
			if (cost <= secondNeeded && TryAssignShips(index + 1, firstNeeded, secondNeeded - cost, openingNeeded))
			{
				second.Add(id);
				return true;
			}
			if (TryAssignShips(index + 1, firstNeeded, secondNeeded, System.Math.Max(0, openingNeeded - 1)))
				return true;

			failed.Add(state);
			return false;
		}
	}
}
