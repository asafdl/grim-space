using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.World.StarSystem.Contracts;

public sealed record ContractTerms(
	ResourceBundle Payment,
	EMerchantSubtype? LeadReward = null);
