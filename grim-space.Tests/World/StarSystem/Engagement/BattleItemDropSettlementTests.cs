using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Objectives;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Tests.Run;
using GrimSpace.Tests.World.StarSystem.Traffic;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Presentation.Scene;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Units;
using BattleUnitType = GrimSpace.Units.Enums.EType;
using RunState = GrimSpace.Run.State;
using StrategicFleetType = GrimSpace.World.StarSystem.Units.EType;

namespace GrimSpace.Tests.World.StarSystem.Engagement;

[StarSystemTestSuite]
public sealed class BattleItemDropSettlementTests
{
	[Fact]
	public void VictoryLootScrap_CommitsImmediatelyAndPreservesBattleRewardTotalsAcrossSave()
	{
		using var fixture = CreateEngagement();
		var first = Drop(fixture.TargetIds[0], "loot-scrap-t4", 4);
		var second = Drop(fixture.TargetIds[1], "loot-scrap-t1", 1);
		var beforeBattleAlloy = fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.ScrapAlloy);
		var beforeBattleCores = fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.IndustrialCore);
		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(
			fixture.Outcome(EBattleResult.Win, first, second)));
		var run = fixture.Run;
		var startingLoot = run.BattleLootResourcesFor(fixture.BattleId);
		var beforeAlloy = run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.ScrapAlloy);
		var beforeCores = run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.IndustrialCore);
		startingLoot.TryGet(ResourceId.ScrapAlloy, out var initialAlloy);
		startingLoot.TryGet(ResourceId.IndustrialCore, out var initialCores);
		Assert.Equal(beforeAlloy - beforeBattleAlloy, initialAlloy);
		Assert.Equal(beforeCores - beforeBattleCores, initialCores);
		var unrelated = Core("unrelated-loot", 1);
		run.ItemInventory.Register(unrelated, RunState.PlayerFleetUnitId);
		var intents = new UserIntentTranslator(RunState.PlayerFleetUnitId, run.StarSystem.ImmediatePlayerActions!);
		var errors = new List<string>();
		var commands = new CoreInventoryCommands(run, intents, () => { }, (_, detail) => errors.Add(detail));

		Assert.False(commands.TryScrapBattleLoot(fixture.BattleId, unrelated.Id));
		Assert.False(commands.TryScrapBattleLoot("wrong-battle", first.Item.Id));
		Assert.Equal(2, errors.Count);
		Assert.True(commands.TryScrapBattleLoot(fixture.BattleId, first.Item.Id));
		Assert.True(commands.TryScrapBattleLoot(fixture.BattleId, second.Item.Id));
		Assert.False(run.ItemInventory.TryGetItem(first.Item.Id, out _));
		Assert.False(run.ItemInventory.TryGetItem(second.Item.Id, out _));
		Assert.True(run.ItemInventory.TryGetItem(unrelated.Id, out _));
		Assert.Equal(beforeAlloy + 150, run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(beforeCores + 1, run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.IndustrialCore));
		var loot = run.BattleLootResourcesFor(fixture.BattleId);
		Assert.True(loot.TryGet(ResourceId.ScrapAlloy, out var alloy));
		Assert.True(loot.TryGet(ResourceId.IndustrialCore, out var cores));
		Assert.Equal(initialAlloy + 150, alloy);
		Assert.Equal(initialCores + 1, cores);
		Assert.True(run.BattleLootResourcesFor("other-battle").IsEmpty);

		var registry = PersistenceRegistry.CreateDefault();
		var document = SaveGameDocument.Create(
			"loot-scrap", fixture.BattleId, run.CaptureSnapshot(registry), options: registry.Options);
		var snapshot = ReflectionJson.Read<RunStateSnapshotDto>(document.Payload, registry.Options);
		using var restored = RunState.FromSnapshot(snapshot, registry);
		Assert.Equal(loot, restored.BattleLootResourcesFor(fixture.BattleId));
		Assert.False(restored.ItemInventory.TryGetItem(first.Item.Id, out _));
	}

	[Fact]
	public void Victory_AwardsCoreAndExposesTheCommittedSettlement()
	{
		using var fixture = CreateEngagement();
		var drop = Drop(fixture.TargetIds[0], "awarded-core", 1);
		var outcome = fixture.Outcome(EBattleResult.Win, drop);

		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(outcome));

		var awarded = Assert.IsType<CoreItem>(fixture.Run.ItemInventory.GetItem(drop.Item.Id));
		Assert.True(drop.Item.Matches(awarded));
		Assert.Null(fixture.Run.ActiveBattle);
		var settlement = Assert.IsType<BattleDropSettlementResult>(
			fixture.Run.BattleDropSettlementFor(fixture.BattleId));
		Assert.Equal(drop.Item.Id, Assert.Single(settlement.AwardedCores).Core.Id);
		Assert.Empty(settlement.ScrapConversions);
		Assert.Contains(
			fixture.Run.StarSystem.Map.Timeline.History(),
			entry => entry is Record<BattleDropAwardedCore>
				{ Value.TargetId: var targetId } && targetId == drop.TargetId);
	}

	[Fact]
	public void Victory_PartialCapacityAwardsInDeathOrderAndConvertsOverflow()
	{
		using var fixture = CreateEngagement();
		for (var index = 0; index < Inventory.MaxStashCores - 1; index++)
			fixture.Run.ItemInventory.Register(Core($"filler-{index}", 1), RunState.PlayerFleetUnitId);

		var first = Drop(fixture.TargetIds[0], "capacity-core-first", 1);
		var second = Drop(fixture.TargetIds[1], "capacity-core-overflow", 4);
		var outcome = fixture.Outcome(EBattleResult.Win, first, second);
		var beforeScrap = fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.ScrapAlloy);
		var beforeCores = fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.IndustrialCore);

		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(outcome));

		Assert.True(fixture.Run.ItemInventory.TryGetItem(first.Item.Id, out _));
		Assert.False(fixture.Run.ItemInventory.TryGetItem(second.Item.Id, out _));
		Assert.Equal(Inventory.MaxStashCores, fixture.Run.ItemInventory
			.StashCoresOwnedBy(RunState.PlayerFleetUnitId).Count);
		Assert.True(fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.ScrapAlloy) > beforeScrap);
		Assert.Equal(beforeCores + 1, fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.IndustrialCore));

		var settlement = Assert.IsType<BattleDropSettlementResult>(
			fixture.Run.BattleDropSettlementFor(fixture.BattleId));
		Assert.Equal(first.Item.Id, Assert.Single(settlement.AwardedCores).Core.Id);
		var conversion = Assert.Single(settlement.ScrapConversions);
		Assert.Equal(second.Item.Id, conversion.Core.Id);
		Assert.Equal(Inventory.ScrapAlloyFor(second.Item), conversion.ScrapAlloy);
		var totalLoot = fixture.Run.BattleLootResourcesFor(fixture.BattleId);
		Assert.True(totalLoot.TryGet(ResourceId.ScrapAlloy, out var lootScrap));
		Assert.Equal(
			fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.ScrapAlloy) - beforeScrap,
			lootScrap);
		Assert.True(totalLoot.TryGet(ResourceId.IndustrialCore, out var lootCores));
		Assert.Equal(
			fixture.Run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.IndustrialCore) - beforeCores,
			lootCores);

		var history = fixture.Run.StarSystem.Map.Timeline.History();
		Assert.Equal(
			new[] { first.TargetId, second.TargetId },
			history.Where(entry =>
					entry is Record<BattleDropAwardedCore>
						or Record<BattleDropConvertedToScrap>)
				.Select(entry => entry switch
				{
					Record<BattleDropAwardedCore> record => record.Value.TargetId,
					Record<BattleDropConvertedToScrap> record => record.Value.TargetId,
					_ => throw new InvalidOperationException("Unexpected battle drop settlement record."),
				}));
		Assert.Contains(
			history.OfType<Record<Transaction>>(),
			record => record.Value.Source == TransactionSource.BattleLoot
				&& record.Value.Change.TryGet(ResourceId.ScrapAlloy, out var amount)
				&& amount == Inventory.ScrapAlloyFor(second.Item)
				&& record.Value.Change.TryGet(ResourceId.IndustrialCore, out var coreAmount)
				&& coreAmount == 1);

		var registry = PersistenceRegistry.CreateDefault();
		var document = SaveGameDocument.Create(
			"drop-settlement",
			fixture.BattleId,
			fixture.Run.CaptureSnapshot(registry),
			options: registry.Options);
		var snapshot = ReflectionJson.Read<RunStateSnapshotDto>(document.Payload, registry.Options);
		using var restored = RunState.FromSnapshot(snapshot, registry);
		var restoredSettlement = Assert.IsType<BattleDropSettlementResult>(
			restored.BattleDropSettlementFor(fixture.BattleId));
		Assert.True(first.Item.Matches(Assert.Single(restoredSettlement.AwardedCores).Core));
		var restoredConversion = Assert.Single(restoredSettlement.ScrapConversions);
		Assert.True(second.Item.Matches(restoredConversion.Core));
		Assert.Equal(conversion.ScrapAlloy, restoredConversion.ScrapAlloy);
		Assert.Equal(totalLoot, restored.BattleLootResourcesFor(fixture.BattleId));
	}

	[Fact]
	public void Victory_OverflowIsRejectedWhenIndustrialCoreBalanceWouldOverflow()
	{
		using var fixture = CreateEngagement();
		for (var index = 0; index < Inventory.MaxStashCores; index++)
			fixture.Run.ItemInventory.Register(Core($"capacity-filler-{index}", 1), RunState.PlayerFleetUnitId);

		var map = fixture.Run.StarSystem.Map;
		var balance = map.PlayerResources.GetBalance(ResourceId.IndustrialCore);
		Assert.True(map.PlayerResources.TryApply(
			ResourceBundle.Of(ResourceId.IndustrialCore, int.MaxValue - balance)));
		var drop = Drop(fixture.TargetIds[0], "overflow-t4-capacity", 4);
		var outcome = fixture.Outcome(EBattleResult.Win, drop);

		Assert.False(SettleBattleItemDropsEffect.CanSettle(map, outcome, RunState.PlayerFleetUnitId));
		Assert.Equal(int.MaxValue, map.PlayerResources.GetBalance(ResourceId.IndustrialCore));
		Assert.False(fixture.Run.ItemInventory.TryGetItem(drop.Item.Id, out _));
	}

	[Fact]
	public void Victory_FullStashConvertsEveryDropToTierBasedScrap()
	{
		using var fixture = CreateEngagement();
		for (var index = 0; index < Inventory.MaxStashCores; index++)
			fixture.Run.ItemInventory.Register(Core($"full-filler-{index}", 1), RunState.PlayerFleetUnitId);

		var first = Drop(fixture.TargetIds[0], "full-stash-core-first", 1);
		var second = Drop(fixture.TargetIds[1], "full-stash-core-second", 2);
		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(
			fixture.Outcome(EBattleResult.Win, first, second)));

		Assert.False(fixture.Run.ItemInventory.TryGetItem(first.Item.Id, out _));
		Assert.False(fixture.Run.ItemInventory.TryGetItem(second.Item.Id, out _));
		var settlement = Assert.IsType<BattleDropSettlementResult>(
			fixture.Run.BattleDropSettlementFor(fixture.BattleId));
		Assert.Empty(settlement.AwardedCores);
		Assert.Equal(
			new[] { Inventory.ScrapAlloyFor(first.Item), Inventory.ScrapAlloyFor(second.Item) },
			settlement.ScrapConversions.Select(conversion => conversion.ScrapAlloy));
	}

	[Fact]
	public void VictoryWithoutDropsRecordsAnEmptySettlement()
	{
		using var fixture = CreateEngagement();

		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(
			fixture.Outcome(EBattleResult.Win)));

		var settlement = Assert.IsType<BattleDropSettlementResult>(
			fixture.Run.BattleDropSettlementFor(fixture.BattleId));
		Assert.Empty(settlement.AwardedCores);
		Assert.Empty(settlement.ScrapConversions);
	}

	[Fact]
	public void Defeat_DoesNotSettleOrAwardDrops()
	{
		using var fixture = CreateEngagement();
		var drop = Drop(fixture.TargetIds[0], "defeat-core", 1);
		var outcome = fixture.Outcome(EBattleResult.Lose, drop);

		Assert.Empty(outcome.PendingItemDrops);
		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(outcome));

		Assert.False(fixture.Run.ItemInventory.TryGetItem(drop.Item.Id, out _));
		Assert.Null(fixture.Run.BattleDropSettlementFor(fixture.BattleId));
	}

	[Fact]
	public void FailedResolutionCanRetryWithoutDuplicatingTheDrop()
	{
		using var fixture = CreateEngagement();
		var drop = Drop(fixture.TargetIds[0], "retry-core", 2);
		fixture.Run.ItemInventory.Register(drop.Item.Clone(), RunState.PlayerFleetUnitId);
		var outcome = fixture.Outcome(EBattleResult.Win, drop);

		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(outcome));

		Assert.Same(outcome, fixture.Run.PendingBattleOutcome);
		Assert.NotNull(fixture.Run.ActiveBattle);
		Assert.Null(fixture.Run.BattleDropSettlementFor(fixture.BattleId));
		fixture.Run.ItemInventory.Remove(drop.Item.Id);
		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(outcome));

		Assert.Null(fixture.Run.PendingBattleOutcome);
		Assert.Null(fixture.Run.ActiveBattle);
		Assert.True(fixture.Run.ItemInventory.TryGetItem(drop.Item.Id, out var awarded));
		Assert.True(drop.Item.Matches(Assert.IsType<CoreItem>(awarded)));
		Assert.Single(Assert.IsType<BattleDropSettlementResult>(
			fixture.Run.BattleDropSettlementFor(fixture.BattleId)).AwardedCores);

		fixture.Run.OnCommittedBattleOutcome(new Record<BattleOutcome>(outcome));
		Assert.Single(Assert.IsType<BattleDropSettlementResult>(
			fixture.Run.BattleDropSettlementFor(fixture.BattleId)).AwardedCores);
	}

	[Fact]
	public void SettlementEffectForkAndUndoDoNotChangeLiveRun()
	{
		using var fixture = CreateEngagement();
		for (var index = 0; index < Inventory.MaxStashCores - 1; index++)
			fixture.Run.ItemInventory.Register(Core($"undo-filler-{index}", 1), RunState.PlayerFleetUnitId);

		var first = Drop(fixture.TargetIds[0], "undo-awarded-core", 1);
		var second = Drop(fixture.TargetIds[1], "undo-overflow-core", 4);
		var outcome = fixture.Outcome(EBattleResult.Win, first, second);
		var liveMap = fixture.Run.StarSystem.Map;
		var liveScrap = liveMap.PlayerResources.GetBalance(ResourceId.ScrapAlloy);
		var liveCores = liveMap.PlayerResources.GetBalance(ResourceId.IndustrialCore);
		var fork = liveMap.Fork();
		var effect = new SettleBattleItemDropsEffect(outcome);
		var runtime = new GrimSpace.World.StarSystem.Runtime.ActorRuntime();

		effect.Apply(fork, runtime, RunState.PlayerFleetUnitId);

		Assert.False(fixture.Run.ItemInventory.TryGetItem(first.Item.Id, out _));
		Assert.Equal(liveScrap, liveMap.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.True(fork.ItemInventory!.TryGetItem(first.Item.Id, out _));
		Assert.Equal(
			liveScrap + Inventory.ScrapAlloyFor(second.Item),
			fork.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(liveCores + 1, fork.PlayerResources.GetBalance(ResourceId.IndustrialCore));

		effect.Undo(fork, runtime, RunState.PlayerFleetUnitId);

		Assert.False(fork.ItemInventory!.TryGetItem(first.Item.Id, out _));
		Assert.Equal(liveScrap, fork.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(liveCores, fork.PlayerResources.GetBalance(ResourceId.IndustrialCore));
	}

	private static EngagementFixture CreateEngagement()
	{
		var run = RunTestKit.CreateFighterSupportRun();
		var map = run.StarSystem.Map;
		const string enemyFleetId = "pirate-drop-settlement";
		var enemyFleet = Factory.Create(
			new Spawn(
				enemyFleetId,
				StrategicFleetType.PirateFleet,
				new Coord(4, 0, 0),
				UnitDefaults.SpeedPerTick(StrategicFleetType.PirateFleet),
				UnitDefaults.EngageRadius(StrategicFleetType.PirateFleet),
				UnitDefaults.VisionRadius(StrategicFleetType.PirateFleet),
				[],
				EFaction.Pirates),
			[BattleUnitType.RepurposedMiner, BattleUnitType.RepurposedMiner],
			"drop-settlement");
		map.FleetRegistry.Add(enemyFleet);
		foreach (var declaration in enemyFleet.Registrations)
			run.ItemInventory.Register(declaration, enemyFleet.State.Id);

		var playerFleet = map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);
		new CommitEngagementEffect(playerFleet.State.Id, enemyFleet.State.Id).Apply(
			map,
			new GrimSpace.World.StarSystem.Runtime.ActorRuntime(),
			playerFleet.State.Id);
		var battleId = map.StateOf(playerFleet.State.Id).CurrentEngagement!.Id;
		run.ActiveBattle = EngagementBattleFactory.Create(
			[playerFleet, enemyFleet],
			run.ItemInventory,
			seed: 42,
			id: battleId,
			initiatorFleetId: playerFleet.State.Id);

		var handoffs = playerFleet.Members
			.Select(member => Handoff(run.ItemInventory.Get(member.Id), defeated: false))
			.Concat(enemyFleet.Members.Select(member =>
				Handoff(run.ItemInventory.Get(member.Id), defeated: true)))
			.ToArray();
		return new EngagementFixture(run, battleId, enemyFleet.Members.Select(member => member.Id).ToArray(), handoffs);
	}

	private static UnitStateHandoff Handoff(ShipInstance ship, bool defeated) =>
		new(
			ship.Id,
			ship.Spec.Chassis,
			defeated ? 0 : ship.CurrentHullPoints,
			ship.CurrentShieldPoints.Clone());

	private static BattleItemDropFact Drop(string targetId, string coreId, int tier) =>
		new(
			targetId,
			Core(coreId, tier),
			new Coord(9, 5, 5),
			UsedTutorialGuarantee: false);

	private static CoreItem Core(string id, int tier) =>
		CoreItemRoller.RollAtTier(
			id,
			ECoreKind.Shield,
			abilityKind: null,
			tier,
			seed: (ulong)(tier * 37 + id.Length));

	private sealed class EngagementFixture(
		RunState run,
		string battleId,
		IReadOnlyList<string> targetIds,
		IReadOnlyList<UnitStateHandoff> handoffs) : IDisposable
	{
		public RunState Run { get; } = run;
		public string BattleId { get; } = battleId;
		public IReadOnlyList<string> TargetIds { get; } = targetIds;

		public BattleOutcome Outcome(EBattleResult result, params BattleItemDropFact[] drops) =>
			new(
				BattleId,
				result,
				handoffs,
				BattleOutcome.EmptyPerformancePoints,
				drops);

		public void Dispose() => Run.Dispose();
	}
}
