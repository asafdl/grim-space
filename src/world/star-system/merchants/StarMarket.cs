namespace GrimSpace.World.StarSystem.Merchants;

public sealed class StarMarket
{
	private readonly MerchantListing[] _merchantListings;

	public IReadOnlyList<MerchantListing> MerchantListings => _merchantListings;

	internal StarMarket(IReadOnlyList<MerchantListing> merchantListings)
	{
		ArgumentNullException.ThrowIfNull(merchantListings);
		_merchantListings = merchantListings.ToArray();
	}

	public StarMarket CloneForFork() =>
		new(_merchantListings.Select(listing => listing.ForkClone()).ToArray());
}
