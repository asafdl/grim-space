using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Persistence;
using GrimSpace.Units.Enums;
using System.Text.Json;

namespace GrimSpace.Tests;

[BattleTestSuite]
public sealed class MultiShipTurnTests
{
	[Fact]
	public async Task PlayerActivationsReplayWithFollowingAiBeforeNextPlayerTurn()
	{
		using var battle = BattleOrchestrator.FromEncounter(
			new BattleEncounter
			{
				Id = "multi-ship-turn",
				Seed = 1,
				Objective = EObjective.EliminateOpponents,
				Spawns =
				[
					PlayerSpawn("fighter", EType.Fighter, 1),
					AiSpawn("carrier", EType.Carrier, 2),
					PlayerSpawn("gunship", EType.Gunship, 3),
				],
			},
			gridSize: 12);

		Assert.Equal(EBattlePhase.PlayerTurn, battle.Phase);
		Assert.Equal("fighter", battle.ActivePlayerId);
		Assert.True(battle.IsAtTurnStart);

		var firstReplay = NextReplay(battle);
		battle.EndTurn();
		var first = await firstReplay;

		Assert.Equal(["fighter", "carrier"], first.ActivationOrder);
		Assert.Equal(EBattlePhase.Replaying, battle.Phase);
		Assert.Equal(1, battle.TurnNumber);

		battle.NotifyReplayComplete();

		Assert.Equal(EBattlePhase.PlayerTurn, battle.Phase);
		Assert.Equal("gunship", battle.ActivePlayerId);
		Assert.True(battle.PlayerAgent.IsPlanning);
		Assert.False(battle.IsAtTurnStart);

		var secondReplay = NextReplay(battle);
		battle.EndTurn();
		var second = await secondReplay;

		Assert.Equal(["gunship"], second.ActivationOrder);
		Assert.Equal(EBattlePhase.Replaying, battle.Phase);
		Assert.Equal(2, battle.TurnNumber);

		battle.NotifyReplayComplete();

		Assert.Equal(EBattlePhase.PlayerTurn, battle.Phase);
		Assert.Equal("fighter", battle.ActivePlayerId);
		Assert.True(battle.IsAtTurnStart);
	}

	[Fact]
	public void HigherInitiativeAiReplaysBeforeFirstPlayerActivation()
	{
		using var battle = BattleOrchestrator.FromEncounter(
			new BattleEncounter
			{
				Id = "ai-initiative-leader",
				Seed = 1,
				Objective = EObjective.EliminateOpponents,
				Spawns =
				[
					AiSpawn("fighter", EType.Fighter, 1),
					PlayerSpawn("gunship", EType.Gunship, 2),
				],
			},
			gridSize: 12);

		Assert.Equal(EBattlePhase.Replaying, battle.Phase);
		Assert.Equal(["fighter"], battle.PendingReplay!.ActivationOrder);

		battle.NotifyReplayComplete();

		Assert.Equal(EBattlePhase.PlayerTurn, battle.Phase);
		Assert.Equal("gunship", battle.ActivePlayerId);
	}

	[Fact]
	public async Task SavedBattleResumesCurrentPlayerWithoutRepeatingCompletedActivationsOrPlans()
	{
		using var battle = BattleOrchestrator.PrepareFromEncounter(
			new BattleEncounter
			{
				Id = "saved-multi-ship-turn",
				Seed = 1,
				Objective = EObjective.EliminateOpponents,
				Spawns =
				[
					BattleSpawnTestKit.Create("enemy", EType.Fighter, ETeam.Enemy,
						new Coord(2, 15, 15), new AiController()),
					BattleSpawnTestKit.Create("first", EType.Gunship, ETeam.Player,
						new Coord(20, 15, 15), new UserExecutionAgent()),
					BattleSpawnTestKit.Create("second", EType.Gunship, ETeam.Player,
						new Coord(24, 15, 15), new UserExecutionAgent()),
				],
			},
			gridSize: 32);

		var enemyReplay = NextReplay(battle);
		battle.Start("test");
		Assert.Equal(["enemy"], (await enemyReplay.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).ActivationOrder);
		battle.NotifyReplayComplete();
		Assert.Equal("first", battle.ActivePlayerId);
		Assert.True(battle.PlayerAgent.TryEnqueue([new MoveStepAction("first")]));

		using (var restored = Restore(battle))
		{
			Assert.Equal("first", restored.ActivePlayerId);
			restored.Start("test");
			Assert.Equal(EBattlePhase.PlayerTurn, restored.Phase);
			Assert.False(restored.IsAtTurnStart);
			Assert.Empty(restored.PlayerAgent.Sim.Actions);
		}

		var firstReplay = NextReplay(battle);
		battle.EndTurn();
		Assert.Equal(["first"], (await firstReplay.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).ActivationOrder);
		battle.NotifyReplayComplete();
		Assert.Equal("second", battle.ActivePlayerId);
		Assert.True(battle.PlayerAgent.TryEnqueue([new MoveStepAction("second")]));

		using var loaded = Restore(battle);
		Assert.Equal("second", loaded.ActivePlayerId);
		Assert.Equal(battle.Engine.World.UnitRegistry.ActivationOrder, loaded.Engine.World.UnitRegistry.ActivationOrder);
		foreach (var unit in battle.Engine.World.UnitRegistry.All)
			Assert.Equal(unit.State.Position, loaded.Engine.World.StateOf(unit.State.Id).Position);

		loaded.Start("test");
		Assert.Equal(EBattlePhase.PlayerTurn, loaded.Phase);
		Assert.Empty(loaded.PlayerAgent.Sim.Actions);
		var finalReplay = NextReplay(loaded);
		loaded.EndTurn();
		Assert.Equal(["second"], (await finalReplay.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).ActivationOrder);
		Assert.Equal(2, loaded.TurnNumber);

		static BattleOrchestrator Restore(BattleOrchestrator original)
		{
			var registry = PersistenceRegistry.CreateDefault();
			var snapshot = SaveDtoMapper.CaptureBattleWorld(original.Engine.World, registry);
			var json = JsonSerializer.Serialize(snapshot, registry.Options);
			var dto = JsonSerializer.Deserialize<BattleWorldSaveDto>(json, registry.Options)!;
			var world = SaveDtoMapper.RestoreBattleWorld(dto, PersistenceRegistry.CreateDefault());
			return BattleOrchestrator.FromSavedWorld(world, "first", start: false);
		}
	}

	private static Task<TurnReplay> NextReplay(BattleOrchestrator battle)
	{
		var ready = new TaskCompletionSource<TurnReplay>(
			TaskCreationOptions.RunContinuationsAsynchronously);
		battle.TurnResolved += OnTurnResolved;
		return ready.Task;

		void OnTurnResolved(TurnReplay replay, int _)
		{
			battle.TurnResolved -= OnTurnResolved;
			ready.TrySetResult(replay);
		}
	}

	private static BattleSpawn PlayerSpawn(string id, EType type, int x) =>
		BattleSpawnTestKit.Create(
			id,
			type,
			ETeam.Player,
			new Coord(x, 1, 1),
			new UserExecutionAgent());

	private static BattleSpawn AiSpawn(string id, EType type, int x) =>
		BattleSpawnTestKit.Create(
			id,
			type,
			ETeam.Enemy,
			new Coord(x, 1, 1),
			new EmptyExecutionAgent());

	private sealed class EmptyExecutionAgent : ExecutionAgent<BattleWorld, ActorRuntime>
	{
		protected override void OnPublishIfReady() => Publish([]);
	}
}
