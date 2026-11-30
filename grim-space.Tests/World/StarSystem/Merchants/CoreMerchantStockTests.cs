using GrimSpace.Math;
using GrimSpace.Run.Items;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class CoreMerchantStockTests(StarMapFixture maps)
{
	[Fact]
	public void NewLead_RollsEightDistinctCoresAndFreezesTheirModifiersAndPrices()
	{
		var map = maps.Fresh(42);
		var contract = BuildLead(map, "core-sale");
		var sale = Assert.IsType<BlackMarketSaleObjective>(contract.Objective);
		var repeated = Assert.IsType<BlackMarketSaleObjective>(BuildLead(map, contract.Id).Objective);

		Assert.Equal(8, sale.CoreOfferings.Count);
		Assert.Equal(ECoreKind.Shield, sale.CoreOfferings[0].Item.Kind);
		Assert.Equal(ECoreKind.Generator, sale.CoreOfferings[1].Item.Kind);
		Assert.Equal(8, sale.CoreOfferings.Select(offer => offer.Item.Id).Distinct().Count());
		for (var slot = 0; slot < sale.CoreOfferings.Count; slot++)
		{
			Assert.True(sale.CoreOfferings[slot].Item.Matches(repeated.CoreOfferings[slot].Item));
			Assert.Equal(sale.CoreOfferings[slot].Cost, repeated.CoreOfferings[slot].Cost);
		}

		for (var bump = 0; bump < 10; bump++)
			map.BumpDebugDangerProgression();
		var newSale = Assert.IsType<BlackMarketSaleObjective>(BuildLead(map, "next-core-sale").Objective);
		Assert.DoesNotContain(newSale.CoreOfferings, offer =>
			sale.CoreOfferings.Any(old => old.Item.Id == offer.Item.Id));
		Assert.All(sale.CoreOfferings, offer =>
			Assert.True(offer.Item.Matches(repeated.CoreOfferings[offer.Slot].Item)));
	}

	[Fact]
	public void RemainingOffers_DrawUniformlyFromAllTenCoreTypes()
	{
		var map = maps.Fresh(42);
		var counts = new Dictionary<CoreSlot, int>();
		for (var lead = 0; lead < 500; lead++)
		{
			var stock = CoreMerchantStock.Roll(map, $"full-pool-{lead}");
			Assert.Contains(stock, offer => offer.Item.Kind == ECoreKind.Shield);
			Assert.Contains(stock, offer => offer.Item.Kind == ECoreKind.Generator);
			foreach (var offer in stock.Skip(2))
			{
				var type = new CoreSlot(offer.Item.Kind, offer.Item.AbilityKind);
				counts[type] = counts.GetValueOrDefault(type) + 1;
			}
		}
		Assert.Contains(new CoreSlot(ECoreKind.Shield), counts.Keys);
		Assert.Contains(new CoreSlot(ECoreKind.Generator), counts.Keys);
		Assert.Equal(10, counts.Count);
		Assert.All(counts.Values, count => Assert.InRange(count, 200, 400));
	}

	[Fact]
	public void Rolls_ExcludeMinerBayCores()
	{
		var map = maps.Fresh(42);
		for (var lead = 0; lead < 64; lead++)
			Assert.DoesNotContain(CoreMerchantStock.Roll(map, $"core-sale-{lead}"),
				offer => offer.Item.AbilityKind == EAbilityKind.MinerBay);
	}

	[Fact]
	public void SeededRoll_PreservesCoreTypesTiersAndModifiers()
	{
		var map = maps.Fresh(42);
		var expected = RollBeforeSharedPool(map, "core-sale");
		var actual = CoreMerchantStock.Roll(map, "core-sale");

		Assert.Equal(expected.Count, actual.Count);
		for (var slot = 0; slot < expected.Count; slot++)
		{
			Assert.True(expected[slot].Item.Matches(actual[slot].Item));
			Assert.Equal(expected[slot].Cost, actual[slot].Cost);
		}
	}

	[Fact]
	public void DangerProgression_IncreasesHigherTierStockAcrossNewLeads()
	{
		var early = maps.Fresh(42);
		var late = early.Fork();
		for (var bump = 0; bump < 10; bump++)
			late.BumpDebugDangerProgression();
		var earlyTiers = new List<int>();
		var lateTiers = new List<int>();
		for (var lead = 0; lead < 500; lead++)
		{
			earlyTiers.AddRange(CoreMerchantStock.Roll(early, $"lead-{lead}").Select(offer => offer.Item.Tier));
			lateTiers.AddRange(CoreMerchantStock.Roll(late, $"lead-{lead}").Select(offer => offer.Item.Tier));
		}

		Assert.True(lateTiers.Average() > earlyTiers.Average());
		Assert.True(lateTiers.Count(tier => tier >= 3) > earlyTiers.Count(tier => tier >= 3));
		Assert.True(lateTiers.Count(tier => tier == 4) > earlyTiers.Count(tier => tier == 4));
	}

	internal static Contract BuildLead(StarMap map, string id, double meetingChance = 0) =>
		ContractFactory.Build(map, id, EContractKind.Lead,
			new LeadCreateArgs(ELeadKind.BlackMarketSale,
				new ContractNarrative("Core sale", "A core seller is available."),
				300, SpaceMeetingChance: meetingChance, MerchantSubtype: EMerchantSubtype.Cores));

	private static IReadOnlyList<CoreMerchantStock.Offering> RollBeforeSharedPool(
		StarMap map,
		string contractId)
	{
		CoreSlot[] coreTypes =
		[
			new(ECoreKind.Shield),
			new(ECoreKind.Generator),
			new(ECoreKind.Weapon, EAbilityKind.ScrapDroneSwarm),
			new(ECoreKind.Weapon, EAbilityKind.LightningCannon),
			new(ECoreKind.Weapon, EAbilityKind.VoidBombLauncher),
			new(ECoreKind.Weapon, EAbilityKind.GoopGun),
			new(ECoreKind.Weapon, EAbilityKind.Ram),
			new(ECoreKind.Weapon, EAbilityKind.HighVelocityRod),
			new(ECoreKind.Weapon, EAbilityKind.RoadsWeDontNeedRoads),
			new(ECoreKind.Weapon, EAbilityKind.ProtectionDrone),
		];
		var dangerWeights = StarSystemDangerProgression.WeightsFor(
			StarSystemDangerProgression.EffectiveCompletedContractCount(map));
		var expectedDanger = dangerWeights.Select((weight, index) => weight * index).Sum();
		var progression = System.Math.Clamp(1 + 2.5 * expectedDanger / 4, 1, 3.5);
		var offerings = new CoreMerchantStock.Offering[CoreMerchantStock.ItemsPerLead];
		for (var slot = 0; slot < offerings.Length; slot++)
		{
			var modifierSeed = StableSeedMixer.From(map.Seed)
				.Add(contractId).Add("core-sale-modifiers").Add(slot).Value;
			var typeRandom = new StableRandom(StableSeedMixer.From(map.Seed)
				.Add(contractId).Add("core-sale-type").Add(slot).Value);
			var type = coreTypes[slot < 2 ? slot : (int)(typeRandom.NextDouble() * coreTypes.Length)];
			var core = CoreItemRoller.Roll(
				$"{contractId}.core-{slot}", type.Kind, type.AbilityKind, progression, modifierSeed);
			offerings[slot] = new CoreMerchantStock.Offering(
				slot, core, CoreMerchantStock.PriceFor(core.Tier));
		}

		return offerings;
	}

	[Fact]
	public void GeneratedLeads_HaveDeterministicEvenCoreAndPilotMix()
	{
		var map = maps.Fresh(42);
		var coreSales = 0;
		for (var index = 0; index < 1_000; index++)
		{
			var args = new LeadCreateArgs(ELeadKind.BlackMarketSale,
				new ContractNarrative("Sale", "Seller."), 300, SpaceMeetingChance: 1);
			var first = (BlackMarketSaleObjective)ContractFactory.Build(
				map, $"mix-{index}", EContractKind.Lead, args).Objective;
			var repeated = (BlackMarketSaleObjective)ContractFactory.Build(
				map, $"mix-{index}", EContractKind.Lead, args).Objective;
			Assert.Equal(first.MerchantSubtype, repeated.MerchantSubtype);
			if (first.MerchantSubtype == EMerchantSubtype.Cores)
				coreSales++;
			else
				Assert.Equal(EMerchantSubtype.BlackMarket, first.MerchantSubtype);
		}
		Assert.InRange(coreSales, 450, 550);
	}
}
