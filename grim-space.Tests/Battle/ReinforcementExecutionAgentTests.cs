using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Ids;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Reinforcements;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Persistence;
using GrimSpace.Units.Enums;
using BoundedGrid = GrimSpace.Math.Grid.Grid;

namespace GrimSpace.Tests;

[BattleTestSuite]
public sealed class ReinforcementExecutionAgentTests
{
	[Fact]
	public void WarningUsesTheCurrentPendingWaveAndOnlyShowsDuringPlayerTurns()
	{
		var encounter = Encounter();
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter, gridSize: 12);
		var world = battle.Engine.World;
		var first = encounter.ReinforcementWaves[0];
		var second = encounter.ReinforcementWaves[1];

		world.Timeline.Clock.Set(2);
		Assert.Null(PresentationFrameBuilder.WarnedReinforcementApproach(world, EBattlePhase.PlayerTurn));
		world.Timeline.Clock.Set(3);
		Assert.Equal(first.Approach, PresentationFrameBuilder.WarnedReinforcementApproach(world, EBattlePhase.PlayerTurn));
		Assert.Null(PresentationFrameBuilder.WarnedReinforcementApproach(world, EBattlePhase.Replaying));

		battle.Engine.Commit(new SpawnReinforcementWaveAction(first.Id));
		Assert.Null(PresentationFrameBuilder.WarnedReinforcementApproach(world, EBattlePhase.PlayerTurn));
		world.Timeline.Clock.Set(5);
		Assert.Equal(second.Approach, PresentationFrameBuilder.WarnedReinforcementApproach(world, EBattlePhase.PlayerTurn));

		battle.Engine.Commit(new SpawnReinforcementWaveAction(second.Id));
		Assert.Null(PresentationFrameBuilder.WarnedReinforcementApproach(world, EBattlePhase.PlayerTurn));
	}

	[Theory]
	[InlineData(0, 4, true, "")]
	[InlineData(0, 4, false, "1")]
	[InlineData(0, 5, false, "1")]
	[InlineData(0, 5, true, "1")]
	[InlineData(0, 7, true, "1,2")]
	[InlineData(1, 5, true, "")]
	[InlineData(1, 6, true, "")]
	[InlineData(1, 7, true, "2")]
	[InlineData(2, 7, false, "")]
	public void AgentPublishesDueWavesOrOneEarlyWave(int committed, int turn, bool hasEnemy, string expected)
	{
		var encounter = Encounter();
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter, gridSize: 12);
		var world = battle.Engine.World;
		for (var id = 1; id <= committed; id++)
			battle.Engine.Commit(new SpawnReinforcementWaveAction(id));
		var (agent, sink) = Agent(world);
		if (!hasEnemy)
			world.StateOf("opening").CurrentHullPoints = 0;

		var proposed = Plan(world, agent, sink, turn);

		Assert.Equal(expected, string.Join(",", proposed.Select(action => action.WaveId)));
		Assert.Equal(encounter.ReinforcementWaves.Skip(committed).Select(wave => wave.Id),
			world.PendingReinforcements.Select(pending => pending.Wave.Id));
	}

	[Fact]
	public void OnlyLiveDeploymentConsumesThePendingWave()
	{
		var encounter = Encounter();
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter, gridSize: 12);
		var world = battle.Engine.World;
		var (agent, sink) = Agent(world);
		var action = Assert.Single(Plan(world, agent, sink, 5));
		Assert.Empty(battle.Engine.Commit(new SpawnReinforcementWaveAction(2)));
		var preview = battle.Engine.CreateSimulation();
		Assert.Empty(preview.World.PendingReinforcements);
		Assert.False(preview.TryEnqueue(action));
		Assert.False(world.UnitRegistry.Contains("reserve-a"));
		Assert.Equal(1, world.PendingReinforcements[0].Wave.Id);

		Assert.Single(battle.Engine.Commit(action).OfType<Record<ReinforcementWaveArrived>>());
		Assert.True(world.UnitRegistry.Contains("reserve-a"));
		Assert.Equal(2, Assert.Single(world.PendingReinforcements).Wave.Id);
		Assert.Empty(Plan(world, agent, sink, 5));
		Assert.Equal(2, Assert.Single(Plan(world, agent, sink, 7)).WaveId);
	}

	[Fact]
	public void WaveRequiresRoomForEveryShipAndCannotBeCommittedTwice()
	{
		var encounter = Encounter();
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter, gridSize: 12);
		var world = battle.Engine.World;
		var wave = encounter.ReinforcementWaves[0] with
		{
			Arrivals = [.. encounter.ReinforcementWaves.SelectMany(wave => wave.Arrivals)],
		};
		world.PendingReinforcements =
			[new(wave, [.. world.PendingReinforcements.SelectMany(pending => pending.Spawns)])];
		var action = new SpawnReinforcementWaveAction(wave.Id);

		var grid = new BoundedGrid(12, 1, 1);
		var blocked = BattleWorld.FromLive([], [], grid,
			Enumerable.Range(0, grid.Width - 1).Select(x => new Coord(x, 0, 0)).ToHashSet(),
			encounter.Id, encounter.Objective, world.EngagedShipIds);
		blocked.PendingReinforcements = world.PendingReinforcements;
		using var engine = new Engine<BattleWorld, ActorRuntime>(blocked, new ActorRuntimes<ActorRuntime>());
		Assert.Empty(engine.Commit(action));
		Assert.Empty(blocked.UnitRegistry.All);
		Assert.Equal(wave.Id, Assert.Single(blocked.PendingReinforcements).Wave.Id);

		var record = Assert.Single(battle.Engine.Commit(action).OfType<Record<ReinforcementWaveArrived>>());
		Assert.Equal(["reserve-a", "reserve-b"], record.Value.ShipIds.ToArray());
		Assert.Single(battle.Engine.Commit(action).OfType<Record<ReinforcementWaveArrived>>());
		Assert.Equal(4, world.UnitRegistry.All.Count());
		Assert.Empty(world.PendingReinforcements);
	}

	[Fact]
	public async Task ClearingTheBoardTriggersEarlyWavesBeforeVictory()
	{
		using var battle = BattleOrchestrator.PrepareFromEncounter(Encounter(), gridSize: 12);
		var world = battle.Engine.World;
		await battle.StartAsync("test");

		world.StateOf("opening").CurrentHullPoints = 0;
		await PlayRound(battle);
		Assert.Equal(EBattleResult.Ongoing, world.battleResult);
		Assert.Equal(2, battle.TurnNumber);
		Assert.True(world.StateOf("reserve-a").IsAlive);
		Assert.Equal(7, Assert.Single(world.PendingReinforcements).Wave.DueTurn);

		world.StateOf("reserve-a").CurrentHullPoints = 0;
		await PlayRound(battle);
		Assert.Equal(EBattleResult.Ongoing, world.battleResult);
		Assert.True(world.StateOf("reserve-b").IsAlive);
		Assert.Empty(world.PendingReinforcements);

		world.StateOf("reserve-b").CurrentHullPoints = 0;
		await PlayRound(battle);
		Assert.Equal(EBattleResult.Win, world.battleResult);
		Assert.Equal(EBattlePhase.BattleOver, battle.Phase);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task SaveRestoresAuthoredScheduleAndPendingWavesWithoutRedeploying(int wavesArrived)
	{
		var encounter = Encounter(useAi: true);
		using var original = BattleOrchestrator.PrepareFromEncounter(encounter, gridSize: 12);
		var world = original.Engine.World;
		world.Timeline.Clock.Set(wavesArrived == 2 ? 7 : 3);
		if (wavesArrived != 0)
			world.StateOf("opening").CurrentHullPoints = 0;
		for (var id = 1; id <= wavesArrived; id++)
			original.Engine.Commit(new SpawnReinforcementWaveAction(id));
		await original.StartAsync("test");
		var registry = PersistenceRegistry.CreateDefault();
		var savedEncounter = ReflectionJson.Read<BattleEncounterSaveDto>(
			ReflectionJson.Write(SaveDtoMapper.CaptureBattleEncounter(encounter)));
		var savedWorld = ReflectionJson.Read<BattleWorldSaveDto>(
			ReflectionJson.Write(SaveDtoMapper.CaptureBattleWorld(world, registry)));
		var restoredEncounter = SaveDtoMapper.RestoreBattleEncounter(savedEncounter);
		var restoredWorld = SaveDtoMapper.RestoreBattleWorld(savedWorld, registry, encounter: restoredEncounter);
		using var restored = BattleOrchestrator.FromSavedWorld(restoredWorld, "player", restoredEncounter, start: false);
		await restored.StartAsync("test");
		Assert.False(restored.PendingReplay?.IsReinforcementArrival ?? false);

		Assert.Equal(world.Timeline.Clock.Current, restored.TurnNumber);
		Assert.Equal(world.PendingReinforcements.Select(pending => pending.Wave.Id),
			restoredWorld.PendingReinforcements.Select(pending => pending.Wave.Id));
		Assert.Equal(world.UnitRegistry.ActivationOrder, restoredWorld.UnitRegistry.ActivationOrder);
		foreach (var (authored, loaded) in encounter.ReinforcementWaves.Zip(restoredEncounter.ReinforcementWaves))
		{
			Assert.Equal((authored.Id, authored.DueTurn, authored.Approach), (loaded.Id, loaded.DueTurn, loaded.Approach));
			Assert.Equal(authored.Arrivals.ToArray(), loaded.Arrivals.ToArray());
		}

		for (var nextWave = wavesArrived; nextWave < encounter.ReinforcementWaves.Count; nextWave++)
		{
			ClearEnemies(world);
			ClearEnemies(restoredWorld);
			await PlayRound(original);
			await PlayRound(restored);
			Assert.Equal(original.TurnNumber, restored.TurnNumber);
			var authoredWave = encounter.ReinforcementWaves[nextWave];
			Assert.Equal(authoredWave.Id, Assert.Single(
				restored.Engine.History().OfType<Record<ReinforcementWaveArrived>>()).Value.WaveId);
		}
		Assert.Empty(restoredWorld.PendingReinforcements);
		foreach (var id in new[] { "reserve-a", "reserve-b" })
			Assert.Equal(world.StateOf(id).Position, restoredWorld.StateOf(id).Position);
		Assert.Equal(new[] { 1, 2 }, restoredWorld.Timeline.ToSnapshot().History.OrderBy(pair => pair.Key)
			.SelectMany(pair => pair.Value.OfType<Record<ReinforcementWaveArrived>>())
			.Select(record => record.Value.WaveId));
		ClearEnemies(world);
		ClearEnemies(restoredWorld);
		await PlayRound(original);
		await PlayRound(restored);
		Assert.Equal(EBattleResult.Win, original.Engine.World.battleResult);
		Assert.Equal(original.Engine.World.battleResult, restoredWorld.battleResult);
	}

	private static void ClearEnemies(BattleWorld world)
	{
		foreach (var unit in world.UnitRegistry.All.Where(unit => unit.Team == ETeam.Enemy))
			unit.State.CurrentHullPoints = 0;
	}

	[Fact]
	public void SaveRejectsPendingWavesThatDoNotMatchTheRoster()
	{
		var encounter = Encounter(useAi: true);
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter, gridSize: 12);
		var registry = PersistenceRegistry.CreateDefault();
		var savedWorld = SaveDtoMapper.CaptureBattleWorld(battle.Engine.World, registry);

		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreBattleWorld(
			savedWorld with { PendingReinforcementWaveIds = [1, 99] }, registry, encounter: encounter));
		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreBattleWorld(
			savedWorld with { PendingReinforcementWaveIds = [2] }, registry, encounter: encounter));
	}

	[Theory]
	[InlineData(false, EBattleResult.Lose)]
	[InlineData(true, EBattleResult.Win)]
	public void PendingReservesDoNotPreventDefeatOrForcedVictory(bool forceWin, EBattleResult expected)
	{
		using var battle = BattleOrchestrator.PrepareFromEncounter(Encounter(), gridSize: 12);
		var world = battle.Engine.World;
		world.StateOf("opening").CurrentHullPoints = 0;
		if (!forceWin)
			world.StateOf("player").CurrentHullPoints = 0;

		var action = forceWin
			? CommitBattleOutcomeDef.Instance.BindForce(EBattleResult.Win, "player")
			: CommitBattleOutcomeDef.Instance.BindEvaluate();
		var outcome = Assert.Single(battle.Engine.Commit(action).OfType<Record<BattleOutcome>>()).Value;

		Assert.Equal(expected, outcome.Result);
		Assert.DoesNotContain(outcome.StateHandoffs, handoff => handoff.Id is "reserve-a" or "reserve-b");
	}

	[Fact]
	public async Task DevDuelPublishesItsReinforcementReplayAtRoundFive()
	{
		var encounter = BattleEncounter.DevDefault(asteroidTerrain: true, reinforcements: true);
		var wave = Assert.Single(encounter.ReinforcementWaves);
		Assert.Equal(5, wave.DueTurn);
		Assert.Equal(3, wave.Arrivals.Length);

		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter);
		var world = battle.Engine.World;
		Assert.Equal(3, world.UnitRegistry.All.Count(unit => unit.Team == ETeam.Enemy));
		Assert.All(wave.Arrivals, arrival => Assert.False(world.UnitRegistry.Contains(arrival.ShipId)));
		world.Timeline.Clock.Set(wave.DueTurn);
		await battle.StartAsync("dev duel");

		Assert.Equal(EBattlePhase.Replaying, battle.Phase);
		Assert.Equal(5, battle.PendingReplayTurn);
		var playback = Assert.IsType<TurnReplay>(battle.PendingReplay);
		Assert.Equal(wave.Arrivals.Select(arrival => arrival.ShipId),
			Assert.Single(playback.History.OfType<Record<ReinforcementWaveArrived>>()).Value.ShipIds);
		Assert.All(wave.Arrivals, arrival =>
			Assert.Equal(arrival.Position, playback.EndStates[arrival.ShipId].Position));
	}

	[Fact]
	public async Task LiveBoundaryDeploysOriginalShipOnAnOpenEdgeCellAndEntersNormalInitiative()
	{
		var encounter = Encounter();
		using var battle = BattleOrchestrator.PrepareFromEncounter(encounter, gridSize: 12);
		var world = battle.Engine.World;
		Assert.Contains("reserve-a", world.EngagedShipIds);
		Assert.False(world.UnitRegistry.Contains("reserve-a"));
		for (var i = 0; i < 3; i++)
			battle.Engine.AdvanceTick();
		await battle.StartAsync("test");

		Assert.Equal(["player", "opening"], await PlayRound(battle, expectedArrival: "reserve-a"));
		Assert.Equal(5, battle.TurnNumber);
		var arrived = world.UnitRegistry.UnitOf("reserve-a");
		Assert.Equal(11, arrived.State.Position.X);
		Assert.NotEqual(world.StateOf("player").Position, arrived.State.Position);
		Assert.Equal(EType.Carrier, arrived.State.Type);
		Assert.False(world.UnitRegistry.Contains("reserve-b"));
		Assert.Single(battle.Engine.History(5).OfType<Record<ReinforcementWaveArrived>>());

		Assert.Contains("reserve-a", await PlayRound(battle));
		Assert.Equal(6, battle.TurnNumber);
		Assert.Contains("reserve-a", await PlayRound(battle, expectedArrival: "reserve-b"));
		Assert.True(world.UnitRegistry.Contains("reserve-b"));
	}

	private static (ReinforcementExecutionAgent, ActionBatchSink) Agent(BattleWorld world)
	{
		var sink = new ActionBatchSink();
		var agent = new ReinforcementExecutionAgent(world);
		agent.Init(BattleActorIds.Rules, sink.WriterFor(BattleActorIds.Rules));
		return (agent, sink);
	}

	private static SpawnReinforcementWaveAction[] Plan(
		BattleWorld world, ReinforcementExecutionAgent agent, ActionBatchSink sink, int turn)
	{
		world.Timeline.Clock.Set(turn);
		agent.SetCanWork(true);
		agent.PlanAndPublish();
		agent.SetCanWork(false);
		return sink.TryTakeBatch(BattleActorIds.Rules, out var batch)
			? batch.Actions.Cast<SpawnReinforcementWaveAction>().ToArray()
			: [];
	}

	private static async Task<IReadOnlyList<string>> PlayRound(BattleOrchestrator battle, string? expectedArrival = null)
	{
		var resolved = new TaskCompletionSource<TurnReplay>(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnResolved(TurnReplay replay, int _) => resolved.SetResult(replay);
		battle.TurnResolved += OnResolved;
		battle.EndTurn();
		var replay = await resolved.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		battle.TurnResolved -= OnResolved;
		battle.NotifyReplayComplete();
		if (expectedArrival is not null)
		{
			var pendingReplay = Assert.IsType<TurnReplay>(battle.PendingReplay);
			Assert.True(pendingReplay.IsReinforcementArrival);
			Assert.Contains(expectedArrival, pendingReplay.History.OfType<Record<ReinforcementWaveArrived>>()
				.SelectMany(fact => fact.Value.ShipIds));
		}
		if (battle.PendingReplay is { IsReinforcementArrival: true } arrival)
		{
			Assert.Equal(EBattlePhase.Replaying, battle.Phase);
			Assert.Equal(battle.TurnNumber, battle.PendingReplayTurn);
			Assert.Empty(arrival.ActivationOrder);
			foreach (var fact in arrival.History.OfType<Record<ReinforcementWaveArrived>>())
			foreach (var id in fact.Value.ShipIds)
			{
				Assert.DoesNotContain(id, arrival.StartStates.Keys);
				Assert.Equal(battle.Engine.World.StateOf(id).Position, arrival.EndStates[id].Position);
			}
			battle.NotifyReplayComplete();
		}
		return replay.ActivationOrder;
	}

	private static BattleEncounter Encounter(bool useAi = false) => new()
	{
		Id = "reinforcements",
		Seed = 1,
		Objective = EObjective.EliminateOpponents,
		Spawns =
		[
			BattleSpawnTestKit.Create("player", EType.Fighter, ETeam.Player, new Coord(11, 5, 5), new UserExecutionAgent()),
			BattleSpawnTestKit.Create("opening", EType.Carrier, ETeam.Enemy, new Coord(4, 5, 5), useAi ? new AiController() : new IdleAgent()),
			BattleSpawnTestKit.Create("reserve-a", EType.Carrier, ETeam.Enemy, new Coord(3, 5, 5), useAi ? new AiController() : new IdleAgent()),
			BattleSpawnTestKit.Create("reserve-b", EType.Carrier, ETeam.Enemy, new Coord(3, 4, 5), useAi ? new AiController() : new IdleAgent()),
		],
		ReinforcementWaves =
		[
			new(1, 5, new Coord(1, 0, 0), [new("reserve-a", new Coord(11, 5, 5), new Coord(-1, 0, 0), Coord.Up)]),
			new(2, 7, new Coord(1, 0, 0), [new("reserve-b", new Coord(11, 5, 6), new Coord(-1, 0, 0), Coord.Up)]),
		],
	};

	private sealed class IdleAgent : ExecutionAgent<BattleWorld, ActorRuntime>
	{
		protected override void OnPublishIfReady() => Publish([]);
	}
}
