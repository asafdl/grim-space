using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Specs;

namespace GrimSpace.Tests.Units;

public sealed class ShipCatalogLoadoutForTierTests
{
	[Fact]
	public void Buzz_T0_SeedsChooseTwoFacesAlongsideRetroAndRemainReproducible()
	{
		var patterns = new HashSet<string>();
		foreach (var seed in Enumerable.Range(0, 100))
		{
			var loadout = ShipCatalog.LoadoutForTier(EType.Buzz, EShipGearTier.T0, seed);
			var repeated = ShipCatalog.LoadoutForTier(EType.Buzz, EShipGearTier.T0, seed);
			var shields = Enum.GetValues<ESpatialOrientation>()
				.Select(face => loadout.BaseShieldPoints[face])
				.ToArray();

			Assert.Equal(50, loadout.BaseHullPoints);
			Assert.Equal(
				new AbilityMount(EAbilityKind.Sting, ESpatialOrientation.Retro),
				Assert.Single(loadout.InstalledAbilities).Mount);
			Assert.Equal(150, loadout.BaseShieldPoints[ESpatialOrientation.Retro]);
			Assert.Equal(3, shields.Count(points => points == 150));
			Assert.Equal(3, shields.Count(points => points == 0));
			AssertLoadoutEquivalent(loadout, repeated);
			patterns.Add(string.Join(",", shields));
		}

		Assert.True(patterns.Count > 1);
	}

	[Fact]
	public void T0_NoSpends_MatchesBaseline_AndIgnoresRollSeed()
	{
		var baseline = RepurposedMinerSpec.Instance.NewDefaultLoadout();
		var t0 = ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T0);
		var t0Seeded = ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T0, rollSeed: 99173);

		AssertLoadoutEquivalent(baseline, t0);
		AssertLoadoutEquivalent(t0, t0Seeded);
		Assert.Equal(0, t0.HullUpgradeTier);
		Assert.All(Enum.GetValues<ESpatialOrientation>(), face =>
			Assert.Equal(0, t0.ShieldUpgradeTiers[face]));
	}

	[Fact]
	public void T0_Fighter_MatchesBaselineRunLoadout()
	{
		var starter = ShipCatalog.NewRunLoadoutFor(EType.Fighter);
		var t0 = ShipCatalog.LoadoutForTier(EType.Fighter, EShipGearTier.T0);

		AssertLoadoutEquivalent(starter, t0);
		Assert.Equal(2, t0.InstalledAbilities.Count);
		var lightningCannon = (LightningCannonSpec)t0.InstalledAbilities
			.Single(ability => ability.Spec.Kind == EAbilityKind.LightningCannon).Spec;
		Assert.Equal(LightningCannonSpec.Baseline, lightningCannon);
	}

	[Fact]
	public void T0_RepurposedMiner_MatchesNewDefaultLoadout()
	{
		var expected = RepurposedMinerSpec.Instance.NewDefaultLoadout();
		var t0 = ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T0);

		AssertLoadoutEquivalent(expected, t0);
	}

	[Fact]
	public void ShipSpecs_ExposeExplicitOperatorClass()
	{
		Assert.Equal(EOperatorClassId.SpaceRanger, ShipCatalog.SpecFor(EType.Fighter).ClassId);
		Assert.Equal(EOperatorClassId.Support, ShipCatalog.SpecFor(EType.RepurposedMiner).ClassId);
		Assert.Equal(EOperatorClassId.Tank, ShipCatalog.SpecFor(EType.IndustrialGooper).ClassId);
		Assert.All(
			new[]
			{
				EType.Gunship,
				EType.Carrier,
				EType.VoidBomb,
			},
			chassis => Assert.Equal(
				EOperatorClassId.Unclassified,
				ShipCatalog.SpecFor(chassis).ClassId));
	}

	private static void AssertLoadoutEquivalent(ShipLoadout expected, ShipLoadout actual)
	{
		Assert.Equal(expected.BaseHullPoints, actual.BaseHullPoints);
		Assert.Equal(expected.HullUpgradeTier, actual.HullUpgradeTier);
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
		{
			Assert.Equal(expected.BaseShieldPoints[face], actual.BaseShieldPoints[face]);
			Assert.Equal(expected.ShieldUpgradeTiers[face], actual.ShieldUpgradeTiers[face]);
		}

		Assert.Equal(expected.InstalledAbilities.Count, actual.InstalledAbilities.Count);
		foreach (var installed in expected.InstalledAbilities)
		{
			var match = actual.InstalledAbilities.Single(a => a.Mount == installed.Mount);
			Assert.Equal(installed.Spec, match.Spec);
		}
	}

	[Fact]
	public void Deterministic_NoSeed_SameLoadoutTwice()
	{
		var first = ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T2);
		var second = ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T2);

		AssertLoadoutEquivalent(first, second);
	}

	[Fact]
	public void Seeded_Reproducible()
	{
		const int seed = 42_001;
		var first = ShipCatalog.LoadoutForTier(EType.Fighter, EShipGearTier.T3, seed);
		var second = ShipCatalog.LoadoutForTier(EType.Fighter, EShipGearTier.T3, seed);

		AssertLoadoutEquivalent(first, second);
	}

	[Fact]
	public void Seeded_CanVary()
	{
		var a = ShipCatalog.LoadoutForTier(EType.Fighter, EShipGearTier.T3, rollSeed: 1);
		var b = ShipCatalog.LoadoutForTier(EType.Fighter, EShipGearTier.T3, rollSeed: 2);

		Assert.False(AreLoadoutEquivalent(a, b));
	}

	[Fact]
	public void BudgetMonotonic_CanonicalPath_IncreasesUpgradeWeight()
	{
		var t0 = UpgradeWeight(ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T0));
		var t1 = UpgradeWeight(ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T1));
		var t2 = UpgradeWeight(ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T2));
		var t3 = UpgradeWeight(ShipCatalog.LoadoutForTier(EType.RepurposedMiner, EShipGearTier.T3));

		Assert.True(t1 >= t0);
		Assert.True(t2 >= t1);
		Assert.True(t3 >= t2);
	}

	[Fact]
	public void NeverExceedsCaps_AtT3_WithManySeeds()
	{
		for (var seed = 0; seed < 100; seed++)
		{
			var loadout = ShipCatalog.LoadoutForTier(EType.Fighter, EShipGearTier.T3, seed);
			Assert.InRange(loadout.HullUpgradeTier, 0, ShipLoadout.MaxHullUpgradeTier);
			foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
				Assert.InRange(loadout.ShieldUpgradeTiers[face], 0, ShipLoadout.MaxShieldUpgradeTier);

			foreach (var installed in loadout.InstalledAbilities)
			{
				Assert.InRange(installed.Spec.DamageUpgradeTier, 0, 3);
				Assert.InRange(installed.Spec.RangeUpgradeTier, 0, 3);
			}
		}
	}

	private static bool AreLoadoutEquivalent(ShipLoadout expected, ShipLoadout actual)
	{
		if (expected.BaseHullPoints != actual.BaseHullPoints
			|| expected.HullUpgradeTier != actual.HullUpgradeTier
			|| expected.InstalledAbilities.Count != actual.InstalledAbilities.Count)
			return false;

		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
		{
			if (expected.BaseShieldPoints[face] != actual.BaseShieldPoints[face]
				|| expected.ShieldUpgradeTiers[face] != actual.ShieldUpgradeTiers[face])
				return false;
		}

		foreach (var installed in expected.InstalledAbilities)
		{
			var match = actual.InstalledAbilities.SingleOrDefault(a => a.Mount == installed.Mount);
			if (match is null || match.Spec != installed.Spec)
				return false;
		}

		return true;
	}

	private static int UpgradeWeight(ShipLoadout loadout)
	{
		var weight = loadout.BaseHullPoints;
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
			weight += loadout.BaseShieldPoints[face];
		weight += loadout.WeaponDamagePercent;
		weight += loadout.OverdriveDamageBonusPercent;
		weight += loadout.Buffs.Count;
		return weight;
	}
}
