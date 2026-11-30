using GrimSpace.Math;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.World.StarSystem.Merchants;

public static class CoreMerchantStock
{
	public const int ItemsPerLead = 8;

	public sealed record Offering(int Slot, CoreItem Item, ResourceBundle Cost);

	public static IReadOnlyList<Offering> Roll(StarMap map, string contractId)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentException.ThrowIfNullOrEmpty(contractId);

		var dangerWeights = StarSystemDangerProgression.WeightsFor(
			StarSystemDangerProgression.EffectiveCompletedContractCount(map));
		var progression = CoreItemRoller.ProgressionMultiplierForDangerWeights(dangerWeights);
		var coreTypes = CoreSlotCatalog.MerchantRollableTypes;
		var offerings = new Offering[ItemsPerLead];
		for (var slot = 0; slot < ItemsPerLead; slot++)
		{
			var seed = StableSeedMixer.From(map.Seed).Add(contractId).Add("core-sale-modifiers").Add(slot).Value;
			var random = new StableRandom(
				StableSeedMixer.From(map.Seed).Add(contractId).Add("core-sale-type").Add(slot).Value);
			var type = coreTypes[slot < 2 ? slot : (int)(random.NextDouble() * coreTypes.Count)];

			var core = CoreItemRoller.Roll(
				$"{contractId}.core-{slot}", type.Kind, type.AbilityKind, progression, seed);
			offerings[slot] = new Offering(slot, core, PriceFor(core.Tier));
		}

		return Array.AsReadOnly(offerings);
	}

	public static ResourceBundle PriceFor(int tier) => tier switch
	{
		1 => ResourceBundle.Create((ResourceId.Credits, 75), (ResourceId.ScrapAlloy, 100)),
		2 => ResourceBundle.Create((ResourceId.Credits, 125), (ResourceId.ScrapAlloy, 120)),
		3 => ResourceBundle.Create(
			(ResourceId.Credits, 250), (ResourceId.ScrapAlloy, 380), (ResourceId.IndustrialCore, 1)),
		4 => ResourceBundle.Create(
			(ResourceId.Credits, 500), (ResourceId.ScrapAlloy, 500), (ResourceId.IndustrialCore, 5)),
		_ => throw new ArgumentOutOfRangeException(nameof(tier), tier, null),
	};

	public static IReadOnlyList<Offering> AvailableFor(StarMap map, LeadSaleMerchantEndpoint endpoint)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(endpoint);
		if (!MerchantPurchaseValidation.EndpointServesMerchantSubtype(map, endpoint, EMerchantSubtype.Cores))
			return [];

		if (!map.ContractRegistry.TryGet(endpoint.ContractId, out var contract)
			|| contract.Objective is not BlackMarketSaleObjective sale
			|| !map.ContractRegistry.TryGetState(endpoint.ContractId, out var state)
			|| state is not LeadContractState lead)
			throw new InvalidOperationException("An active core sale requires lead state.");

		return sale.CoreOfferings
			.Where(offer => !lead.PurchasedCoreSlots.Contains(offer.Slot))
			.ToArray();
	}
}

public sealed record CorePurchaseCommitted(
	string ContractId, int Slot, CoreItem Item, ResourceBundle Cost);
