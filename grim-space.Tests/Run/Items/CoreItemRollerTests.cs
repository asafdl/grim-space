using GrimSpace.Math;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Run.Items;

public sealed class CoreItemRollerTests
{
	[Fact]
	public void Roll_IsDeterministicAndUsesDistinctEligibleModifiersWithinTheirBands()
	{
		var slots = Enum.GetValues<EAbilityKind>()
			.Select(ability => (Kind: ECoreKind.Weapon, Ability: (EAbilityKind?)ability))
			.Append((ECoreKind.Shield, null))
			.Append((ECoreKind.Generator, null));
		foreach (var (kind, ability) in slots)
		{
			var pool = ability is { } weapon
				? CoreModifierCatalog.RollableWeaponModifiersFor(weapon)
				: CoreModifierCatalog.RollableModifiersFor(kind);
			var tiers = new HashSet<int>();
			for (ulong seed = 0; seed < 300; seed++)
			{
				var core = CoreItemRoller.Roll("core", kind, ability, 3.5, seed);
				var repeated = CoreItemRoller.Roll("core", kind, ability, 3.5, seed);
				Assert.True(core.Matches(repeated));
				Assert.Equal(kind, core.Kind);
				Assert.Equal(ability, core.AbilityKind);
				Assert.InRange(core.Tier, 1, 4);
				Assert.Equal(core.Tier, core.Modifiers.Count);
				Assert.Equal(core.Tier, core.Modifiers.Select(modifier => modifier.Kind).Distinct().Count());
				tiers.Add(core.Tier);
				foreach (var modifier in core.Modifiers)
				{
					Assert.Contains(pool, roll => roll.Kind == modifier.Kind);
					var (minimum, maximum) = CoreModifierCatalog.ValueBandFor(modifier.Kind);
					Assert.InRange(modifier.Value, minimum, maximum);
				}
			}
			Assert.Equal(new[] { 1, 2, 3, 4 }, tiers.Order());
		}
	}

	[Fact]
	public void RollTier_UsesApprovedT4ProbabilitiesAtBothProgressionLimits()
	{
		var random = new StableRandom(123);
		var initialT4 = 0;
		var maximumT4 = 0;
		const int samples = 100_000;
		for (var i = 0; i < samples; i++)
		{
			var roll = random.NextDouble();
			if (CoreItemRoller.RollTier(1, roll) == 4)
				initialT4++;
			if (CoreItemRoller.RollTier(3.5, roll) == 4)
				maximumT4++;
		}

		Assert.InRange(initialT4, 150, 250);
		Assert.InRange(maximumT4, 4_800, 5_300);
	}

	[Fact]
	public void Roll_UsesPoolWeightsAndUniformInclusiveValueBands()
	{
		var damageCount = 0;
		var heatCount = 0;
		var values = new Dictionary<int, int>();
		for (ulong seed = 0; seed < 50_000; seed++)
		{
			var core = CoreItemRoller.Roll("core", ECoreKind.Weapon, EAbilityKind.MinerBay, 1, seed);
			if (core.Tier != 1)
				continue;
			var modifier = Assert.Single(core.Modifiers);
			if (modifier.Kind == ECoreModifierKind.AbilityDamageFlat)
			{
				damageCount++;
				values[modifier.Value] = values.GetValueOrDefault(modifier.Value) + 1;
			}
			else if (modifier.Kind == ECoreModifierKind.HeatGainPercent)
			{
				heatCount++;
			}
		}

		Assert.InRange((double)damageCount / heatCount, 1.8, 2.2);
		var (minimum, maximum) = CoreModifierCatalog.ValueBandFor(ECoreModifierKind.AbilityDamageFlat);
		Assert.Equal(maximum - minimum + 1, values.Count);
		var average = (double)damageCount / values.Count;
		Assert.All(values.Values, count => Assert.InRange(count, average * 0.5, average * 1.5));
	}

	[Fact]
	public void RollAtTier_UsesWeightedModifierSelectionAndValueBands()
	{
		foreach (var slot in CoreSlotCatalog.MerchantRollableTypes)
		{
			var pool = slot.AbilityKind is { } ability
				? CoreModifierCatalog.RollableWeaponModifiersFor(ability)
				: CoreModifierCatalog.RollableModifiersFor(slot.Kind);
			for (ulong seed = 0; seed < 100; seed++)
			{
				var core = CoreItemRoller.RollAtTier(
					"core", slot.Kind, slot.AbilityKind, 1, seed);
				Assert.Equal(1, core.Tier);
				var modifier = Assert.Single(core.Modifiers);
				Assert.Contains(pool, roll => roll.Kind == modifier.Kind);
				var (minimum, maximum) = CoreModifierCatalog.ValueBandFor(modifier.Kind);
				Assert.InRange(modifier.Value, minimum, maximum);
			}
		}
	}

	[Fact]
	public void ProgressionMultiplierForDangerWeights_MatchesMerchantCurve()
	{
		Assert.Equal(1, CoreItemRoller.ProgressionMultiplierForDangerWeights([1, 0, 0, 0, 0]));
		Assert.Equal(3.5, CoreItemRoller.ProgressionMultiplierForDangerWeights([0, 0, 0, 0, 1]));
	}

	[Theory]
	[InlineData(0.99)]
	[InlineData(3.51)]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public void Roll_RejectsInvalidProgression(double progression) =>
		Assert.Throws<ArgumentOutOfRangeException>(() =>
			CoreItemRoller.Roll("core", ECoreKind.Shield, null, progression, 1));

	[Fact]
	public void Roll_RejectsIncompatibleCoreKindsAndAbilities()
	{
		Assert.Throws<ArgumentException>(() => CoreItemRoller.Roll("core", ECoreKind.Weapon, null, 1, 1));
		Assert.Throws<ArgumentException>(() => CoreItemRoller.Roll("core", ECoreKind.Shield, EAbilityKind.Ram, 1, 1));
		Assert.Throws<ArgumentException>(() => CoreItemRoller.Roll("core", ECoreKind.Weapon, (EAbilityKind)999, 1, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => CoreItemRoller.Roll("core", (ECoreKind)999, null, 1, 1));
	}
}
