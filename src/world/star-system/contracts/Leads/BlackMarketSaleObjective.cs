using System.Text.Json.Serialization;
using GrimSpace.Math.Grid;
using GrimSpace.World.StarSystem.Areas;
using GrimSpace.World.StarSystem.Merchants;

namespace GrimSpace.World.StarSystem.Contracts.Objectives;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(BlackMarketFacilityDestination), "facility")]
[JsonDerivedType(typeof(BlackMarketSpaceMeetingDestination), "space-meeting")]
public abstract record BlackMarketSaleDestination;

public sealed record BlackMarketFacilityDestination(
	string PoiId,
	string FacilityId) : BlackMarketSaleDestination;

public sealed record BlackMarketSpaceMeetingDestination(
	string MeetingId,
	string ContactName,
	AreaPick SearchArea) : BlackMarketSaleDestination
{
	public Coord Position => SearchArea.SpawnPoints[0];
}

public sealed record BlackMarketSaleObjective : ILeadObjective
{
	public ELeadKind LeadKind => ELeadKind.BlackMarketSale;
	public BlackMarketSaleDestination Destination { get; }
	public EMerchantSubtype MerchantSubtype { get; }
	public int DurationTicks { get; }
	public IReadOnlyList<CoreMerchantStock.Offering> CoreOfferings { get; }

	public BlackMarketSaleObjective(
		BlackMarketSaleDestination destination,
		EMerchantSubtype merchantSubtype,
		int durationTicks,
		IReadOnlyList<CoreMerchantStock.Offering>? coreOfferings = null)
	{
		ArgumentNullException.ThrowIfNull(destination);
		if (!Enum.IsDefined(merchantSubtype))
			throw new ArgumentOutOfRangeException(nameof(merchantSubtype), merchantSubtype, null);
		ArgumentOutOfRangeException.ThrowIfLessThan(durationTicks, 1);
		var stock = coreOfferings?.ToArray() ?? [];
		if (merchantSubtype == EMerchantSubtype.Cores)
		{
			if (stock.Length != CoreMerchantStock.ItemsPerLead
				|| stock.Any(offer => offer is null || offer.Item is null || offer.Cost is null)
				|| !stock.Select(offer => offer.Slot).SequenceEqual(Enumerable.Range(0, stock.Length))
				|| stock.Select(offer => offer.Item.Id).Distinct(StringComparer.Ordinal).Count() != stock.Length
				|| stock.Any(offer => offer.Cost.IsEmpty || offer.Cost.Any(entry => entry.Value <= 0)))
				throw new ArgumentException(
					"Core sales require eight uniquely identified, priced slots.", nameof(coreOfferings));
		}
		else if (stock.Length != 0)
		{
			throw new ArgumentException("Only core merchants may offer cores.", nameof(coreOfferings));
		}

		Destination = destination;
		MerchantSubtype = merchantSubtype;
		DurationTicks = durationTicks;
		CoreOfferings = Array.AsReadOnly(stock);
	}
}
