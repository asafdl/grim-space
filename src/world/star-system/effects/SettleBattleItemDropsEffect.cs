using GrimSpace.Battle.Objectives;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class SettleBattleItemDropsEffect(BattleOutcome outcome)
	: IEffect<StarMap, ActorRuntime>
{
	private Plan? _appliedPlan;
	private ChangeResourceEffect? _scrapResourceEffect;

	public static bool CanSettle(StarMap world, BattleOutcome outcome, string actorId) =>
		TryPrepare(world, outcome, actorId, out _);

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (_appliedPlan is not null)
			throw new InvalidOperationException("Battle item drops have already been settled by this effect.");
		if (!TryPrepare(world, outcome, actorId, out var plan))
			throw new InvalidOperationException(
				$"Battle item drops for '{outcome.BattleId}' cannot be settled in the current world.");

		var records = new List<IRecord>();
		records.AddRange(plan.Result.AwardedCores.Select(core => new Record<BattleDropAwardedCore>(core)));
		records.AddRange(plan.Result.ScrapConversions.Select(conversion =>
			new Record<BattleDropConvertedToScrap>(conversion)));

		var registeredCoreIds = new List<string>(plan.Result.AwardedCores.Count);
		var scrapWasApplied = false;
		try
		{
			if (!plan.ScrapChange.IsEmpty)
			{
				_scrapResourceEffect = new ChangeResourceEffect(TransactionSource.BattleLoot, plan.ScrapChange);
				var resourceRecords = _scrapResourceEffect.Apply(world, runtime, actorId);
				if (resourceRecords.Count == 0)
					throw new InvalidOperationException(
						$"Battle item scrap conversion for '{outcome.BattleId}' could not be applied.");

				scrapWasApplied = true;
				records.AddRange(resourceRecords);
				if (plan.ScrapChange.TryGet(ResourceId.IndustrialCore, out var industrialCores))
				{
					// Alloy is already represented by the settlement records, including in older saves.
					records.Add(new Record<BattleLootResourceAward>(new(
						outcome.BattleId,
						ResourceBundle.Of(ResourceId.IndustrialCore, industrialCores))));
				}
			}

			if (plan.Inventory is not null)
			{
				foreach (var award in plan.Result.AwardedCores)
				{
					plan.Inventory.Register(award.Core.Clone(), actorId);
					registeredCoreIds.Add(award.Core.Id);
				}
			}

			records.Add(new Record<BattleDropSettlementResult>(plan.Result));
			_appliedPlan = plan;
			return records;
		}
		catch
		{
			foreach (var coreId in registeredCoreIds.AsEnumerable().Reverse())
				plan.Inventory!.Remove(coreId);
			if (scrapWasApplied)
				_scrapResourceEffect!.Undo(world, runtime, actorId);
			_scrapResourceEffect = null;
			throw;
		}
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (_appliedPlan is not { } plan)
			return;

		if (plan.Inventory is not null)
		{
			foreach (var award in plan.Result.AwardedCores.Reverse())
				plan.Inventory.Remove(award.Core.Id);
		}

		_scrapResourceEffect?.Undo(world, runtime, actorId);
		_scrapResourceEffect = null;
		_appliedPlan = null;
	}

	private static bool TryPrepare(
		StarMap world,
		BattleOutcome outcome,
		string actorId,
		out Plan plan)
	{
		ArgumentNullException.ThrowIfNull(world);
		ArgumentNullException.ThrowIfNull(outcome);
		ArgumentException.ThrowIfNullOrEmpty(actorId);
		plan = null!;

		if (outcome.Result != EBattleResult.Win
			|| string.IsNullOrEmpty(outcome.BattleId)
			|| !string.Equals(actorId, State.PlayerFleetUnitId, StringComparison.Ordinal)
			|| HasSettlement(world, outcome.BattleId))
			return false;

		var drops = outcome.PendingItemDrops;
		var inventory = world.ItemInventory;
		if (drops.Count > 0 && inventory is null)
			return false;

		var targetIds = new HashSet<string>(StringComparer.Ordinal);
		var itemIds = new HashSet<string>(StringComparer.Ordinal);
		var stashCount = inventory?.StashCoresOwnedBy(actorId).Count ?? 0;
		var awarded = new List<BattleDropAwardedCore>();
		var converted = new List<BattleDropConvertedToScrap>();

		foreach (var drop in drops)
		{
			if (string.IsNullOrEmpty(drop.TargetId)
				|| drop.Item is null
				|| string.IsNullOrEmpty(drop.Item.Id)
				|| !targetIds.Add(drop.TargetId)
				|| !itemIds.Add(drop.Item.Id)
				|| inventory?.TryGetItem(drop.Item.Id, out _) == true)
				return false;

			if (stashCount + awarded.Count < Inventory.MaxStashCores)
			{
				awarded.Add(new BattleDropAwardedCore(outcome.BattleId, drop.TargetId, drop.Item));
				continue;
			}

			int conversionAmount;
			try
			{
				conversionAmount = Inventory.ScrapAlloyFor(drop.Item);
			}
			catch (OverflowException)
			{
				return false;
			}

			converted.Add(new BattleDropConvertedToScrap(
				outcome.BattleId,
				drop.TargetId,
				drop.Item,
				conversionAmount));
		}

		ResourceBundle scrapChange;
		try
		{
			scrapChange = Inventory.ScrapYieldFor(converted.Select(conversion => conversion.Core));
		}
		catch (OverflowException)
		{
			return false;
		}
		if (!world.PlayerResources.CanApply(scrapChange))
			return false;

		plan = new Plan(
			inventory,
			scrapChange,
			new BattleDropSettlementResult(outcome.BattleId, awarded, converted));
		return true;
	}

	private static bool HasSettlement(StarMap world, string battleId) =>
		world.Timeline.ToSnapshot().History.Values
			.SelectMany(entries => entries)
			.OfType<Record<BattleDropSettlementResult>>()
			.Any(record => string.Equals(record.Value.BattleId, battleId, StringComparison.Ordinal));

	private sealed record Plan(
		Inventory? Inventory,
		ResourceBundle ScrapChange,
		BattleDropSettlementResult Result);
}
