using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Run.Items;

public sealed record BattleLootResourceAward(string BattleId, ResourceBundle Resources);

public sealed record BattleDropAwardedCore(
	string BattleId,
	string TargetId,
	CoreItem Core);

public sealed record BattleDropConvertedToScrap(
	string BattleId,
	string TargetId,
	CoreItem Core,
	int ScrapAlloy);

public sealed record BattleDropSettlementResult
{
	public string BattleId { get; }
	public IReadOnlyList<BattleDropAwardedCore> AwardedCores { get; }
	public IReadOnlyList<BattleDropConvertedToScrap> ScrapConversions { get; }

	public BattleDropSettlementResult(
		string BattleId,
		IReadOnlyList<BattleDropAwardedCore> AwardedCores,
		IReadOnlyList<BattleDropConvertedToScrap> ScrapConversions)
	{
		ArgumentException.ThrowIfNullOrEmpty(BattleId);
		ArgumentNullException.ThrowIfNull(AwardedCores);
		ArgumentNullException.ThrowIfNull(ScrapConversions);
		this.BattleId = BattleId;
		this.AwardedCores = Array.AsReadOnly(AwardedCores.ToArray());
		this.ScrapConversions = Array.AsReadOnly(ScrapConversions.ToArray());
	}
}
