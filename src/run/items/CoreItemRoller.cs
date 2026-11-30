using GrimSpace.Math;
using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Run.Items;

public static class CoreItemRoller
{
	private const double MinProgressionMultiplier = 1;
	private const double MaxProgressionMultiplier = 3.5;

	private static readonly (int Tier, double Weight)[] TierWeights =
	[
		(1, 850),
		(2, 120),
		(3, 28),
		(4, 2),
	];

	public static CoreItem Roll(
		string id,
		ECoreKind kind,
		EAbilityKind? abilityKind,
		double progressionMultiplier,
		ulong seed)
	{
		ValidateCore(id, kind, abilityKind);

		var random = new StableRandom(seed);
		var tier = RollTier(progressionMultiplier, random.NextDouble());
		return RollAtTier(id, kind, abilityKind, tier, random);
	}

	public static CoreItem RollAtTier(
		string id,
		ECoreKind kind,
		EAbilityKind? abilityKind,
		int tier,
		ulong seed)
	{
		ValidateCore(id, kind, abilityKind);
		if (tier <= 0)
			throw new ArgumentOutOfRangeException(nameof(tier), tier, null);

		return RollAtTier(id, kind, abilityKind, tier, new StableRandom(seed));
	}

	public static double ProgressionMultiplierForDangerWeights(IReadOnlyList<float> dangerWeights)
	{
		ArgumentNullException.ThrowIfNull(dangerWeights);
		if (dangerWeights.Count == 0)
			throw new ArgumentException("At least one danger weight is required.", nameof(dangerWeights));

		for (var index = 0; index < dangerWeights.Count; index++)
		{
			var weight = dangerWeights[index];
			if (!float.IsFinite(weight) || weight < 0)
				throw new ArgumentOutOfRangeException(nameof(dangerWeights), weight, null);
		}

		var expectedDanger = dangerWeights.Select((weight, index) => weight * index).Sum();
		return System.Math.Clamp(1 + 2.5 * expectedDanger / 4, MinProgressionMultiplier, MaxProgressionMultiplier);
	}

	private static CoreItem RollAtTier(
		string id,
		ECoreKind kind,
		EAbilityKind? abilityKind,
		int tier,
		StableRandom random)
	{
		var pool = (abilityKind is { } ability
			? CoreModifierCatalog.RollableWeaponModifiersFor(ability)
			: CoreModifierCatalog.RollableModifiersFor(kind)).ToList();
		if (pool.Count < tier)
			throw new InvalidOperationException($"Core pool for '{kind}' has fewer than {tier} modifiers.");

		var modifiers = new List<CoreModifier>(tier);
		for (var i = 0; i < tier; i++)
		{
			var index = WeightedPick.Index(pool, roll => roll.Weight, random.NextDouble());
			var chosen = pool[index];
			pool.RemoveAt(index);
			var (minimum, maximum) = CoreModifierCatalog.ValueBandFor(chosen.Kind);
			var value = minimum + (int)(random.NextDouble() * (maximum - minimum + 1));
			modifiers.Add(new CoreModifier(chosen.Kind, value));
		}

		return new CoreItem(id, kind, tier, modifiers, abilityKind);
	}

	private static void ValidateCore(string id, ECoreKind kind, EAbilityKind? abilityKind)
	{
		ArgumentException.ThrowIfNullOrEmpty(id);
		if (!Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
		if (kind == ECoreKind.Weapon)
		{
			if (abilityKind is null || !Enum.IsDefined(abilityKind.Value))
				throw new ArgumentException("Weapon cores require a valid ability kind.", nameof(abilityKind));
		}
		else if (abilityKind is not null)
		{
			throw new ArgumentException("Only weapon cores may specify an ability kind.", nameof(abilityKind));
		}
	}

	internal static int RollTier(double progressionMultiplier, double unitRoll)
	{
		if (!double.IsFinite(progressionMultiplier)
			|| progressionMultiplier < MinProgressionMultiplier
			|| progressionMultiplier > MaxProgressionMultiplier)
			throw new ArgumentOutOfRangeException(nameof(progressionMultiplier));
		if (!double.IsFinite(unitRoll) || unitRoll < 0 || unitRoll >= 1)
			throw new ArgumentOutOfRangeException(nameof(unitRoll));

		return WeightedPick.Of(
			TierWeights,
			entry => entry.Weight * System.Math.Pow(progressionMultiplier, entry.Tier - 1),
			unitRoll).Tier;
	}
}
