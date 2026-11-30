using System.Text.Json;
using System.Text.Json.Nodes;
using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Persistence;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests;

[BattleTestSuite]
public sealed class BattleItemDropTests
{
	private const string PlayerId = "player";
	private const string BattleId = "test-battle";
	private const string MinerId = "miner";
	private static readonly Coord PlayerPosition = new(3, 5, 5);

	[Theory]
	[InlineData(1, 13)]
	[InlineData(10, 40)]
	[InlineData(30, 100)]
	[InlineData(10_000, 100)]
	public void ChancePercentForPower_SaturatesAtOneHundred(int power, int expected) =>
		Assert.Equal(expected, BattleItemDropReaction.ChancePercentForPower(power));

	[Fact]
	public void LethalEnemyOnEnemyImpactCreatesDeterministicDropAtDeathPosition()
	{
		const string sourceId = "enemy-source";
		var seed = SeedForSuccessfulChance(MinerId, 19);
		var (first, records) = KillInFreshBattle(seed, sourceId);
		var (repeated, _) = KillInFreshBattle(seed, sourceId);

		Assert.True(first.Item.Matches(repeated.Item));
		Assert.Equal(new Coord(9, 5, 5), first.DeathPosition);
		Assert.Equal($"{BattleId}.drop.{MinerId}", first.Item.Id);
		Assert.False(first.UsedTutorialGuarantee);
		var recordArray = records.ToArray();
		var impactIndex = Array.FindIndex(recordArray, record => record is Record<ImpactFacts>);
		var dropIndex = Array.FindIndex(recordArray, record => record is Record<BattleItemDropFact>);
		Assert.InRange(impactIndex, 0, recordArray.Length - 1);
		Assert.InRange(dropIndex, 0, recordArray.Length - 1);
		Assert.True(impactIndex < dropIndex);
	}

	[Fact]
	public void MultipleLethalImpactsKeepDropRecordsInDeathOrder()
	{
		const string firstId = "first-miner";
		const string secondId = "second-miner";
		var seed = SeedForSuccessfulChance([firstId, secondId], 19);
		var first = BattleTestFixture.RepurposedMiner(new Coord(8, 5, 5), firstId);
		var second = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), secondId);
		SetLethal(first);
		SetLethal(second);
		using var battle = BeginBattle(new BattleDropContext(seed, 1, false), first, second);
		var world = battle.Engine.World;
		var action = new HighVelocityRodAction(PlayerId, ESpatialOrientation.Forward);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var records = new List<IRecord>();

		BattleEffectTestKit.ApplyEffects(
			action,
			world,
			runtime,
			[
				Damage(world, firstId, PlayerId),
				Damage(world, secondId, PlayerId),
			],
			records);

		Assert.Equal(
			new[] { firstId, secondId },
			world.PendingItemDrops.Select(drop => drop.TargetId));
		Assert.Equal(
			new[] { firstId, secondId },
			records.OfType<Record<ImpactFacts>>().Select(record => record.Value.TargetId));
		Assert.Equal(
			new[] { firstId, secondId },
			records.OfType<Record<BattleItemDropFact>>().Select(record => record.Value.TargetId));
	}

	[Fact]
	public void TutorialGuaranteesFirstEligibleMinerAsTierOneAndDoesNotGuaranteeTheNext()
	{
		var seed = SeedForSuccessfulChance("second-miner", 19);
		var firstMiner = BattleTestFixture.RepurposedMiner(new Coord(8, 5, 5), "first-miner");
		var secondMiner = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), "second-miner");
		SetLethal(firstMiner);
		SetLethal(secondMiner);
		using var battle = BeginBattle(
			new BattleDropContext(seed, 2.5, IsScriptedFirstTutorialBattle: true),
			firstMiner,
			secondMiner);

		Kill(battle, firstMiner.State.Id);
		Assert.True(battle.Engine.World.TutorialMinerDropConsumed);
		Kill(battle, secondMiner.State.Id);

		var drops = battle.Engine.World.PendingItemDrops;
		Assert.Equal(new[] { "first-miner", "second-miner" }, drops.Select(drop => drop.TargetId));
		Assert.True(drops[0].UsedTutorialGuarantee);
		Assert.Equal(1, drops[0].Item.Tier);
		Assert.False(drops[1].UsedTutorialGuarantee);
	}

	[Fact]
	public void TutorialTypeSelectionCanChooseEveryEligibleSupportCoreType()
	{
		var pool = CoreSlotCatalog.RollableTypesFor(EOperatorClassId.Support);
		for (var index = 0; index < pool.Count; index++)
		{
			var seed = SeedForTypeIndex(MinerId, pool.Count, index);
			var miner = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), MinerId);
			SetLethal(miner);
			using var battle = BeginBattle(
				new BattleDropContext(seed, 1, IsScriptedFirstTutorialBattle: true),
				miner);

			Kill(battle, MinerId);

			var drop = Assert.Single(battle.Engine.World.PendingItemDrops);
			Assert.Equal(pool[index].Kind, drop.Item.Kind);
			Assert.Equal(pool[index].AbilityKind, drop.Item.AbilityKind);
		}
	}

	[Fact]
	public void PlayerUnlistedAndSpawnedUnitsDoNotDrop()
	{
		var seed = SeedForSuccessfulChance(MinerId, 19);

		var playerMiner = BattleTestFixture.ScrapPlayer(PlayerPosition);
		var playerEnemy = BattleTestFixture.Enemy(new Coord(9, 5, 5));
		SetLethal(playerMiner);
		using (var battle = BattleTestFixture.BeginSimulation(
			playerMiner,
			playerEnemy,
			BattleTestFixture.Grid(),
			new HashSet<Coord>(),
			dropContext: new BattleDropContext(seed, 1, false)))
		{
			Kill(battle, playerMiner.State.Id);
			Assert.Empty(battle.Engine.World.PendingItemDrops);
		}

		var unlistedEnemy = BattleTestFixture.Enemy(new Coord(9, 5, 5));
		SetLethal(unlistedEnemy);
		using (var battle = BeginBattle(new BattleDropContext(seed, 1, false), unlistedEnemy))
		{
			Kill(battle, unlistedEnemy.State.Id);
			Assert.Empty(battle.Engine.World.PendingItemDrops);
		}

		var enemy = BattleTestFixture.Enemy(new Coord(9, 5, 5));
		using (var battle = BeginBattle(new BattleDropContext(seed, 1, false), enemy))
		{
			var spawnedMiner = BattleTestFixture.RepurposedMiner(new Coord(10, 5, 5), "spawned-miner");
			SetLethal(spawnedMiner);
			battle.Engine.World.UnitRegistry.Add(spawnedMiner);

			Kill(battle, spawnedMiner.State.Id);

			Assert.Empty(battle.Engine.World.PendingItemDrops);
		}
	}

	[Fact]
	public void LethalImpactCannotDropTwiceForTheSameTarget()
	{
		var seed = SeedForSuccessfulChance(MinerId, 19);
		var miner = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), MinerId);
		SetLethal(miner);
		using var battle = BeginBattle(new BattleDropContext(seed, 1, false), miner);

		var firstRecords = Kill(battle, MinerId);
		var secondRecords = Kill(battle, MinerId);

		Assert.Single(firstRecords.OfType<Record<ImpactFacts>>());
		Assert.Empty(secondRecords);
		Assert.Single(battle.Engine.World.PendingItemDrops);
	}

	[Fact]
	public void DropStateForksAndUndoRestoresTutorialGuarantee()
	{
		var miner = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), MinerId);
		SetLethal(miner);
		using var battle = BeginBattle(
			new BattleDropContext(42, 1, IsScriptedFirstTutorialBattle: true),
			miner);
		var world = battle.Engine.World;
		var preview = world.ForkForSimulation();
		var action = new HighVelocityRodAction(PlayerId, ESpatialOrientation.Forward);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var effects = BattleEffectTestKit.ApplyEffects(
			action,
			preview,
			runtime,
			[Damage(preview, MinerId, PlayerId)]);

		Assert.Empty(world.PendingItemDrops);
		Assert.Single(preview.PendingItemDrops);
		Assert.True(preview.TutorialMinerDropConsumed);
		var forkedPreview = preview.Fork();
		Assert.True(forkedPreview.TutorialMinerDropConsumed);

		ExecutionHelper.UndoEffects(effects, action, preview, runtime);

		Assert.Empty(preview.PendingItemDrops);
		Assert.False(preview.TutorialMinerDropConsumed);
		Assert.Single(forkedPreview.PendingItemDrops);
		Assert.True(world.StateOf(MinerId).IsAlive);
	}

	[Fact]
	public void EncounterDropContextIsCopiedIntoBattleWorldAndForks()
	{
		var context = new BattleDropContext(1234, 2.25, true);
		var player = BattleSpawnTestKit.Create(
			"player",
			EType.Fighter,
			ETeam.Player,
			PlayerPosition,
			new UserExecutionAgent());
		var enemy = BattleSpawnTestKit.Create(
			MinerId,
			EType.RepurposedMiner,
			ETeam.Enemy,
			new Coord(9, 5, 5),
			new AiController());
		var encounter = new BattleEncounter
		{
			Id = BattleId,
			Seed = context.Seed,
			DropContext = context,
			Spawns = [player, enemy],
			Objective = EObjective.EliminateOpponents,
		};
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter);
		var fork = battle.Engine.World.Fork();

		Assert.Equal(context, battle.Engine.World.DropContext);
		Assert.Equal(context, fork.DropContext);
	}

	[Fact]
	public void OutcomeIncludesImmutableDropsOnlyForVictory()
	{
		var miner = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), MinerId);
		SetLethal(miner);
		using var battle = BeginBattle(
			new BattleDropContext(42, 1, IsScriptedFirstTutorialBattle: true),
			miner);
		Kill(battle, MinerId);

		var victory = CommitBattleOutcomeRules.CaptureOutcome(
			battle.Engine.World,
			EBattleResult.Win);
		var drop = Assert.Single(victory.PendingItemDrops);
		var defeat = CommitBattleOutcomeRules.CaptureOutcome(
			battle.Engine.World,
			EBattleResult.Lose);

		Assert.True(drop.UsedTutorialGuarantee);
		Assert.Empty(defeat.PendingItemDrops);
		Assert.Throws<NotSupportedException>(() =>
			((IList<BattleItemDropFact>)victory.PendingItemDrops).Add(drop));
	}

	[Fact]
	public void PendingDropContextAndTimelineFactRoundTrip()
	{
		var miner = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), MinerId);
		SetLethal(miner);
		var context = new BattleDropContext(73, 2.25, IsScriptedFirstTutorialBattle: true);
		using var battle = BeginBattle(context, miner);
		var committedRecords = Kill(battle, MinerId);
		var world = battle.Engine.World;
		world.Timeline.Append(committedRecords.Cast<ITimelineEntry>().ToArray());
		var registry = PersistenceRegistry.CreateDefault();

		var dto = SaveDtoMapper.CaptureBattleWorld(world, registry);
		var restored = SaveDtoMapper.RestoreBattleWorld(dto, registry);
		var restoredDrop = Assert.Single(restored.PendingItemDrops);
		var timelineDrop = Assert.Single(restored.Timeline.ToSnapshot().History.Values
			.SelectMany(entries => entries)
			.OfType<Record<BattleItemDropFact>>());

		Assert.Equal(context, restored.DropContext);
		Assert.True(world.PendingItemDrops[0].Item.Matches(restoredDrop.Item));
		Assert.Equal(world.PendingItemDrops[0].DeathPosition, restoredDrop.DeathPosition);
		Assert.True(restoredDrop.UsedTutorialGuarantee);
		Assert.True(restored.TutorialMinerDropConsumed);
		Assert.True(restoredDrop.Item.Matches(timelineDrop.Value.Item));

		var legacyJson = JsonSerializer.SerializeToNode(dto, registry.Options)!.AsObject();
		legacyJson.Remove("dropContext");
		legacyJson.Remove("pendingItemDrops");
		var legacyDto = legacyJson.Deserialize<BattleWorldSaveDto>(registry.Options)!;
		var legacy = SaveDtoMapper.RestoreBattleWorld(legacyDto, registry);
		Assert.Equal(BattleDropContext.Default(0), legacy.DropContext);
		Assert.Empty(legacy.PendingItemDrops);
	}

	private static (BattleItemDropFact Drop, IReadOnlyList<IRecord> Records) KillInFreshBattle(
		int seed,
		string sourceId)
	{
		var source = Factory.Create(
			ShipInstance.FromCatalog(sourceId, EType.Fighter),
			ETeam.Enemy,
			new Coord(8, 5, 5),
			new AiController());
		var miner = BattleTestFixture.RepurposedMiner(new Coord(9, 5, 5), MinerId);
		SetLethal(miner);
		using var battle = BeginBattle(new BattleDropContext(seed, 2.25, false), source, miner);
		var records = Kill(battle, MinerId, sourceId);
		return (Assert.Single(battle.Engine.World.PendingItemDrops), records);
	}

	private static BattleOrchestrator BeginBattle(BattleDropContext context, params Unit[] enemies) =>
		BattleTestFixture.BeginSimulation(
			BattleTestFixture.Player(PlayerPosition),
			enemies,
			BattleTestFixture.Grid(),
			new HashSet<Coord>(),
			dropContext: context);

	private static IReadOnlyList<IRecord> Kill(
		BattleOrchestrator battle,
		string targetId,
		string actorId = PlayerId)
	{
		var world = battle.Engine.World;
		var action = new HighVelocityRodAction(actorId, ESpatialOrientation.Forward);
		var records = new List<IRecord>();
		BattleEffectTestKit.ApplyEffects(
			action,
			world,
			battle.Engine.ActorRuntimes.For(actorId),
			[Damage(world, targetId, actorId)],
			records);
		return records;
	}

	private static DamageUnitEffect Damage(BattleWorld world, string targetId, string actorId) =>
		new(
			EImpactCause.HighVelocityRod,
			targetId,
			world.StateOf(actorId).Position + Coord.Forward * 2,
			1);

	private static void SetLethal(Unit unit)
	{
		unit.State.CurrentHullPoints = 1;
		unit.State.CurrentShieldPoints.Fill(0);
	}

	private static int SeedForSuccessfulChance(string targetId, int chancePercent) =>
		SeedForSuccessfulChance([targetId], chancePercent);

	private static int SeedForSuccessfulChance(IReadOnlyList<string> targetIds, int chancePercent) =>
		Enumerable.Range(0, 100_000).First(seed =>
			targetIds.All(targetId =>
				new StableRandom(SeedFor(seed, targetId, "battle-item-drop-chance"))
					.NextDouble() < chancePercent / 100.0));

	private static int SeedForTypeIndex(string targetId, int count, int expectedIndex) =>
		Enumerable.Range(0, 100_000).First(seed =>
			(int)(new StableRandom(SeedFor(seed, targetId, "battle-item-drop-type")).NextDouble() * count)
				== expectedIndex);

	private static ulong SeedFor(int seed, string targetId, string purpose) =>
		StableSeedMixer.From(seed)
			.Add(BattleId)
			.Add(targetId)
			.Add(purpose)
			.Value;
}
