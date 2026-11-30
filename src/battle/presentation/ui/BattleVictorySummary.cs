using System.Globalization;
using System.Text;
using GrimSpace.Battle.Objectives;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Battle.Presentation.Ui;

public sealed record BattleVictoryPilotRow(
	string DisplayName,
	string PortraitId,
	string ShipLine,
	int DamageDealt,
	int DamageTaken,
	int HealingDone,
	int ExperienceEarned,
	int ExperiencePointsBefore,
	int ExperiencePointsAfter,
	char ScoreGrade,
	bool IsScrapped = false);

public sealed record BattleVictorySummary(
	IReadOnlyList<BattleVictoryPilotRow> Pilots,
	BattleDropSettlementResult? DropSettlement = null,
	BattleVictoryLoot? Loot = null)
{
	public bool HasDropRewards =>
		DropSettlement is { } settlement
		&& (settlement.AwardedCores.Count > 0 || settlement.ScrapConversions.Count > 0);

	internal string PresentationKey(bool strategicBattle, EBattleResult result)
	{
		var builder = new StringBuilder();
		Append(builder, strategicBattle);
		Append(builder, result.ToString());
		Append(builder, Pilots.Count);
		foreach (var pilot in Pilots)
		{
			Append(builder, pilot.DisplayName);
			Append(builder, pilot.PortraitId);
			Append(builder, pilot.ShipLine);
			Append(builder, pilot.DamageDealt);
			Append(builder, pilot.DamageTaken);
			Append(builder, pilot.HealingDone);
			Append(builder, pilot.ExperienceEarned);
			Append(builder, pilot.ExperiencePointsBefore);
			Append(builder, pilot.ExperiencePointsAfter);
			Append(builder, pilot.ScoreGrade.ToString());
			Append(builder, pilot.IsScrapped);
		}

		if (result == EBattleResult.Win && HasDropRewards && DropSettlement is { } settlement)
		{
			Append(builder, settlement.BattleId);
			Append(builder, settlement.AwardedCores.Count);
			foreach (var awarded in settlement.AwardedCores)
			{
				Append(builder, awarded.BattleId);
				Append(builder, awarded.TargetId);
				AppendCore(builder, awarded.Core);
			}

			Append(builder, settlement.ScrapConversions.Count);
			foreach (var conversion in settlement.ScrapConversions)
			{
				Append(builder, conversion.BattleId);
				Append(builder, conversion.TargetId);
				AppendCore(builder, conversion.Core);
				Append(builder, conversion.ScrapAlloy);
			}
		}

		return builder.ToString();
	}

	private static void AppendCore(StringBuilder builder, CoreItem core)
	{
		Append(builder, core.Id);
		Append(builder, core.Kind.ToString());
		Append(builder, core.AbilityKind?.ToString() ?? string.Empty);
		Append(builder, core.Tier);
		Append(builder, core.Modifiers.Count);
		foreach (var modifier in core.Modifiers)
		{
			Append(builder, modifier.Kind.ToString());
			Append(builder, modifier.Value);
		}
	}

	internal string LootPresentationKey()
	{
		var builder = new StringBuilder();
		if (Loot is not { } loot)
			return string.Empty;
		Append(builder, loot.Cores.Count);
		foreach (var core in loot.Cores)
		{
			Append(builder, core is not null);
			if (core is not null)
				AppendCore(builder, core);
		}
		foreach (var (id, amount) in loot.Resources.OrderBy(entry => entry.Key))
		{
			Append(builder, id.ToString());
			Append(builder, amount);
		}
		return builder.ToString();
	}

	private static void Append(StringBuilder builder, bool value) =>
		Append(builder, value ? "1" : "0");

	private static void Append(StringBuilder builder, int value) =>
		Append(builder, value.ToString(CultureInfo.InvariantCulture));

	private static void Append(StringBuilder builder, string value) =>
		builder.Append(value.Length).Append(':').Append(value);
}

public sealed record BattleVictoryLoot(IReadOnlyList<CoreItem?> Cores, ResourceBundle Resources);
