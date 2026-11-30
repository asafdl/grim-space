using GrimSpace.Battle.Objectives;
using GrimSpace.Math;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Run;

/// <summary>Power-based scrap and rolled industrial cores from destroyed ships or wreckage contracts.</summary>
public static class LootCatalog
{
	private const int ScrapPerPower = 50;
	private const int HighPowerIndustrialCoreThreshold = 10;
	private const float IndustrialCoreDropChance = 0.08f;

	//TODO: need to find a better system, battle outcome is just the outcome of battle, has no concept of friend foe
	public static LootResult For(BattleOutcome outcome)
	{
		var rolls = new List<LootRoll>();
		foreach (var handoff in outcome.StateHandoffs)
		{
			if (handoff.CurrentHullPoints > 0)
				continue;

			var awarded = SalvageFromShip(handoff.Chassis, handoff.GearTier);
			if (!awarded.IsEmpty)
				rolls.Add(new LootRoll(handoff.Id, handoff.Chassis, awarded));
		}

		return new LootResult(rolls, SumRolls(rolls));
	}

	public static ResourceBundle SalvageFromShip(ShipPowerLevel wreck, StableRandom rng) =>
		AwardSalvage(wreck.Power, rng.NextDouble);

	public static ResourceBundle SalvageFromShip(EType chassis, EShipGearTier gearTier) =>
		AwardSalvage(ShipPowerCatalog.PowerFor(chassis, gearTier), Random.Shared.NextDouble);

	public static ResourceBundle SalvageFromShip(EType chassis, EShipGearTier gearTier, StableRandom rng) =>
		AwardSalvage(ShipPowerCatalog.PowerFor(chassis, gearTier), rng.NextDouble);

	private static ResourceBundle AwardSalvage(int power, Func<double> roll)
	{
		if (power <= 0)
			return ResourceBundle.Empty;

		var baseScrap = power * ScrapPerPower;
		var scrapAmount = (int)System.Math.Round(baseScrap * (0.8 + roll() * 0.4));
		if (power > HighPowerIndustrialCoreThreshold && roll() < IndustrialCoreDropChance)
		{
			return ResourceBundle.Create(
				(ResourceId.ScrapAlloy, scrapAmount),
				(ResourceId.IndustrialCore, 1));
		}

		return ResourceBundle.Of(ResourceId.ScrapAlloy, scrapAmount);
	}

	private static ResourceBundle SumRolls(IReadOnlyList<LootRoll> rolls)
	{
		var totals = new Dictionary<ResourceId, int>();
		foreach (var roll in rolls)
		{
			foreach (var (id, amount) in roll.Awarded)
				totals[id] = totals.GetValueOrDefault(id) + amount;
		}

		return ResourceBundle.Create(totals);
	}
}

public sealed record LootResult(IReadOnlyList<LootRoll> Rolls, ResourceBundle Total);

public sealed record LootRoll(string TacticalUnitId, EType Kind, ResourceBundle Awarded);
