using GrimSpace.Battle;
using GrimSpace.Battle.Objectives;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Run;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Tests.World.StarSystem;
using GrimSpace.Tests.World.StarSystem.Traffic;
using RunState = GrimSpace.Run.State;

namespace GrimSpace.Tests.World.StarSystem.Engagement;

[StarSystemTestSuite]
public sealed class EngagementCommitTests(StarMapFixture maps)
{
	[Fact]
	public void CommitEngagementEffect_EmitsOneEngagementCommittedRecord()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, RunState.PlayerFleetUnitId);
		var pirateId = "pirate-a";
		AddPirate(map, pirateId);
		PrepareAwaitingDecision(map, pirateId);

		var records = new CommitEngagementEffect(RunState.PlayerFleetUnitId, pirateId)
			.Apply(map, new ActorRuntime(), RunState.PlayerFleetUnitId);

		var record = Assert.IsType<Record<EngagementCommitted>>(Assert.Single(records));
		Assert.Equal(map.StateOf(RunState.PlayerFleetUnitId).CurrentEngagement!.Id, record.Value.EngagementId);
		Assert.Equal(
			new[] { pirateId, RunState.PlayerFleetUnitId },
			record.Value.ParticipantFleetIds);
	}

	[Fact]
	public void SimulationPeek_DoesNotNotifyRunEngagementSubscribers()
	{
		using var run = RunState.CreateNewRun(42);
		AddPirate(run.StarSystem.Map, "pirate-a");
		PrepareAwaitingDecision(run.StarSystem.Map, "pirate-a");

		var notifications = 0;
		using var subscription = run.StarSystem.Subscribe<Record<EngagementCommitted>>(_ => notifications++);

		var sim = run.StarSystem.CreateSimulation();
		Assert.True(sim.TryEnqueue(new EngageAction(RunState.PlayerFleetUnitId)));
		_ = sim.Peek(new EngageAction(RunState.PlayerFleetUnitId));

		Assert.Equal(0, notifications);
	}

	[Fact]
	public void CommittedEngagement_CreatesOneActiveBattle()
	{
		using var run = RunState.CreateNewRun(42);
		var battleReady = 0;
		run.BattleReady += () => battleReady++;

		CommitPlayerEngagement(run);

		Assert.NotNull(run.ActiveBattle);
		Assert.Equal(1, battleReady);
	}

	[Fact]
	public void DuplicateEngagementFacts_DoNotCreateDuplicateBattles()
	{
		using var run = RunState.CreateNewRun(42);
		var battleReady = 0;
		run.BattleReady += () => battleReady++;
		var fact = CommitPlayerEngagement(run);
		var firstBattle = run.ActiveBattle;

		run.ReceiveEngagementFact(new Record<EngagementCommitted>(fact));

		Assert.Same(firstBattle, run.ActiveBattle);
		Assert.Equal(1, battleReady);
	}

	[Fact]
	public void ResolvedEngagement_DoesNotRelaunchOrStayEngaged()
	{
		using var run = RunState.CreateNewRun(42);
		var battleReady = 0;
		run.BattleReady += () => battleReady++;
		var fact = CommitPlayerEngagement(run);
		using (var orchestrator = run.CreateActiveBattleOrchestrator())
			orchestrator.ForceOutcome(EBattleResult.Win);

		Assert.Null(run.ActiveBattle);
		var launchesAfterResolution = battleReady;

		run.ReceiveEngagementFact(new Record<EngagementCommitted>(fact));

		Assert.Null(run.ActiveBattle);
		Assert.Equal(launchesAfterResolution, battleReady);
		Assert.NotEqual(
			EEngagementPhase.Engaged,
			EngagementAssertions.Phase(run.StarSystem.Map.StateOf(RunState.PlayerFleetUnitId)));
	}

	[Fact]
	public void DuplicateResolvedOutcome_ReleasesActiveBattle()
	{
		using var run = RunState.CreateNewRun(42);
		var fact = CommitPlayerEngagement(run);
		var battle = run.ActiveBattle;
		using (var orchestrator = run.CreateActiveBattleOrchestrator())
			orchestrator.ForceOutcome(EBattleResult.Win);

		run.ActiveBattle = battle;
		run.StarSystem.Map.StateOf(RunState.PlayerFleetUnitId).CurrentEngagement =
			new GrimSpace.World.StarSystem.Units.Engagement(
			fact.EngagementId,
			EEngagementPhase.Engaged,
			RunState.PlayerFleetUnitId,
			[RunState.PlayerFleetUnitId],
			HuntedBy: null,
			Hunting: null);

		run.OnCommittedBattleOutcome(new Record<BattleOutcome>(
			new BattleOutcome(fact.EngagementId, EBattleResult.Win, [])));

		Assert.Null(run.ActiveBattle);
		Assert.Null(run.StarSystem.Map.StateOf(RunState.PlayerFleetUnitId).CurrentEngagement);
		Assert.True(run.TryReturnFromBattle(fact.EngagementId));
	}

	[Fact]
	public void NonPlayerEngagement_DoesNotLaunchPlayerBattle()
	{
		using var run = RunState.CreateNewRun(42);
		var hunterId = "hunter-a";
		var preyId = "prey-b";
		var fact = new EngagementCommitted(
			"npc-engagement",
			hunterId,
			[hunterId, preyId]);

		var battleReady = 0;
		run.BattleReady += () => battleReady++;
		run.ReceiveEngagementFact(new Record<EngagementCommitted>(fact));

		Assert.Null(run.ActiveBattle);
		Assert.Equal(0, battleReady);
	}

	[Fact]
	public void CreateActiveBattleOrchestrator_SubscribesBeforeReturn()
	{
		using var run = RunState.CreateNewRun(42);
		CommitPlayerEngagement(run);

		using var orchestrator = run.CreateActiveBattleOrchestrator();
		orchestrator.ForceOutcome(EBattleResult.Win);

		Assert.Null(run.ActiveBattle);
	}

	[Fact]
	public void CommittedOutcome_ResolvesStarSystemWithoutSession()
	{
		using var run = RunState.CreateNewRun(42);
		var pirateId = "pirate-a";
		CommitPlayerEngagement(run);
		using var orchestrator = run.CreateActiveBattleOrchestrator();
		orchestrator.ForceOutcome(EBattleResult.Win);

		Assert.Null(run.ActiveBattle);
		Assert.False(run.StarSystem.Map.FleetRegistry.Contains(pirateId));
	}

	[Fact]
	public void ForcedDefeat_DestroysFieldedSquadAndResolvesThroughNormalRunFlow()
	{
		using var run = RunState.CreateNewRun(42);
		var shipIds = run.GetFieldedShipIds().ToArray();
		Assert.True(shipIds.Length > 1);
		var engagement = CommitPlayerEngagement(run);
		using var orchestrator = run.CreateActiveBattleOrchestrator();
		BattleOutcome? outcome = null;
		using var subscription = orchestrator.Subscribe<Record<BattleOutcome>>(
			record => outcome = record.Value);

		orchestrator.ForceOutcome(EBattleResult.Lose);

		Assert.Equal(EBattleResult.Lose, orchestrator.Engine.World.battleResult);
		Assert.Equal(GrimSpace.Battle.EBattlePhase.BattleOver, orchestrator.Phase);
		Assert.NotNull(outcome);
		Assert.Equal(EBattleResult.Lose, outcome.Result);
		Assert.All(shipIds, shipId =>
		{
			Assert.False(orchestrator.Engine.World.StateOf(shipId).IsAlive);
			Assert.Contains(outcome.StateHandoffs, handoff =>
				handoff.Id == shipId && handoff.CurrentHullPoints == 0);
			Assert.False(run.ItemInventory.TryGet(shipId, out _));
			Assert.False(run.PilotRegistry.TryGetForShip(shipId, out _));
		});
		Assert.True(run.StarSystem.Map.FleetRegistry.Contains("pirate-a"));
		Assert.False(run.StarSystem.Map.FleetRegistry.Contains(RunState.PlayerFleetUnitId));
		Assert.Null(run.ActiveBattle);
		Assert.True(run.IsRunOver);
		Assert.Equal(1, run.CaptureStatisticsSummary().BattlesLost);
		Assert.True(run.TryReturnFromBattle(engagement.EngagementId));
	}

	[Fact]
	public void RegeneratingStarSystem_DisposesOldEngagementSubscription()
	{
		using var run = RunState.CreateNewRun(42);
		var oldSystem = run.StarSystem;
		var notifications = 0;
		using var probe = oldSystem.Subscribe<Record<EngagementCommitted>>(_ => notifications++);

		run.RegenerateMap(99);

		Assert.NotSame(oldSystem, run.StarSystem);
		CommitPlayerEngagement(run);
		Assert.Equal(0, notifications);
	}

	[Fact]
	public void ResourceTransitions_SurviveMapRegenerationOnSameRun()
	{
		using var run = RunState.CreateNewRun(42);
		var inbox = run.Transitions;
		run.RegenerateMap(77);

		Assert.Same(inbox, run.Transitions);
		Assert.NotNull(run.StarSystem);
	}

	[Fact]
	public void DevDuelPath_DoesNotRequireActiveBattle()
	{
		using var run = RunState.CreateNewRun(42);
		Assert.Null(run.ActiveBattle);
		Assert.Throws<InvalidOperationException>(() => run.CreateActiveBattleOrchestrator());
	}

	[Fact]
	public void FailedBattleLaunch_RestoresAwaitingDecisionInsteadOfEngagedLimbo()
	{
		using var run = RunState.CreateNewRun(42);
		var pirateId = "pirate-a";
		var pirate = StarSystemTestHarness.CreatePirateFleet(
			pirateId,
			new Coord(4, 0, 0),
			GrimSpace.World.Factions.EFaction.Pirates);
		run.StarSystem.Map.FleetRegistry.Add(new Fleet(
			pirate.State,
			[new FleetMember("unregistered-pirate-ship")],
			[]));
		PrepareAwaitingDecision(run.StarSystem.Map, pirateId);

		run.StarSystem.PlayerAgent!.TryEnqueue([new EngageAction(RunState.PlayerFleetUnitId)]);
		run.StarSystem.AdvanceClock();

		Assert.Null(run.ActiveBattle);
		Assert.Equal(
			EEngagementPhase.AwaitingDecision,
			EngagementAssertions.Phase(run.StarSystem.Map.StateOf(RunState.PlayerFleetUnitId)));
		Assert.True(run.StarSystem.Map.WaitingForPlayerInput);
		Assert.True(EngagementQueries.TryGetPendingPlayerEngagement(
			run.StarSystem.Map,
			RunState.PlayerFleetUnitId,
			out _));
	}

	[Fact]
	public void EngageAfterContact_AdoptsPreparedBattleWithWarmMoveCache()
	{
		using var run = RunState.CreateNewRun(42);
		var battleReady = 0;
		run.BattleReady += () => battleReady++;
		FundHazardPay(run);
		ReachPlayerContact(run, "pirate-a");

		run.StarSystem.PlayerAgent!.TryEnqueue([new EngageAction(RunState.PlayerFleetUnitId)]);
		run.StarSystem.AdvanceClock();
		Assert.True(SpinWait.SpinUntil(() => !run.IsBattleLaunching, TimeSpan.FromSeconds(30)));
		run.CompleteBattleLaunch();

		Assert.Equal(1, battleReady);
		Assert.NotNull(run.ActiveBattle);
		using var battle = run.CreateActiveBattleOrchestrator();
		Assert.Equal(EBattlePhase.PlayerTurn, battle.Phase);
		Assert.Equal(1, battle.MovePreview.BuildCount);
		battle.MovePreview.GetPaths(battle.PlayerAgent.Sim, battle.PlayerId);
		Assert.Equal(1, battle.MovePreview.BuildCount);
	}

	[Fact]
	public void MutualPursueSamePirate_ContactEngageLaunchesOneMatchingBattle()
	{
		using var run = RunState.CreateNewRun(42);
		var battleReady = 0;
		run.BattleReady += () => battleReady++;
		FundHazardPay(run);
		var map = run.StarSystem.Map;
		const string pirateId = "pirate-mutual";
		AddPirate(map, pirateId);
		var runtime = new ActorRuntime();

		new SetEngagementIntentEffect(pirateId, RunState.PlayerFleetUnitId)
			.Apply(map, runtime, pirateId);
		var pirateHuntId = map.StateOf(pirateId).CurrentEngagement!.Id;
		new SetEngagementIntentEffect(RunState.PlayerFleetUnitId, pirateId)
			.Apply(map, runtime, RunState.PlayerFleetUnitId);
		var playerHuntId = map.StateOf(RunState.PlayerFleetUnitId).CurrentEngagement!.Id;

		Assert.NotEqual(pirateHuntId, playerHuntId);
		Assert.Equal(playerHuntId, map.StateOf(pirateId).CurrentEngagement!.Id);
		Assert.Equal(pirateId, EngagementAssertions.Hunting(map.StateOf(RunState.PlayerFleetUnitId)));
		Assert.Equal(RunState.PlayerFleetUnitId, EngagementAssertions.HuntedBy(map.StateOf(pirateId)));
		Assert.Null(EngagementAssertions.Hunting(map.StateOf(pirateId)));

		new SetTravelTargetEffect(
			RunState.PlayerFleetUnitId,
			TravelTarget.Fleet(pirateId, EContactIntent.Engagement))
			.Apply(map, runtime, RunState.PlayerFleetUnitId);
		run.StarSystem.CommitSetup(new ReachContactAction(RunState.PlayerFleetUnitId, pirateId));
		Assert.True(EngagementQueries.TryGetPendingPlayerEngagement(map, RunState.PlayerFleetUnitId, out _));

		run.StarSystem.PlayerAgent!.TryEnqueue([new EngageAction(RunState.PlayerFleetUnitId)]);
		run.StarSystem.AdvanceClock();
		Assert.True(SpinWait.SpinUntil(() => !run.IsBattleLaunching, TimeSpan.FromSeconds(30)));
		run.CompleteBattleLaunch();

		Assert.Equal(1, battleReady);
		Assert.NotNull(run.ActiveBattle);
		Assert.Equal(playerHuntId, run.ActiveBattle.Id);
		Assert.True(EngagementQueries.TryGetCommittedPlayerEngagement(
			map, RunState.PlayerFleetUnitId, out var committed));
		Assert.Equal(playerHuntId, committed.EngagementId);
		using var battle = run.CreateActiveBattleOrchestrator();
		Assert.Equal(run.ActiveBattle.Id, battle.Engine.World.BattleId);
		Assert.Equal(GrimSpace.Battle.EBattlePhase.PlayerTurn, battle.Phase);
		foreach (var spawn in run.ActiveBattle.Spawns.Where(spawn => spawn.Team == ETeam.Player))
		{
			Assert.NotNull(spawn.Pilot?.PortraitId);
			Assert.Equal(
				spawn.Pilot!.PortraitId,
				battle.Engine.ActorRuntimes.For(spawn.Ship.Id).PortraitId);
		}
	}

	[Fact]
	public void FleeAfterContact_DiscardsPreparedBattle()
	{
		using var run = RunState.CreateNewRun(42);
		FundHazardPay(run);
		ReachPlayerContact(run, "pirate-a");
		var engagementId = run.StarSystem.Map.StateOf(RunState.PlayerFleetUnitId).CurrentEngagement!.Id;

		run.StarSystem.PlayerAgent!.TryEnqueue([new FleeAction(RunState.PlayerFleetUnitId)]);
		run.StarSystem.AdvanceClock();
		run.ReceiveEngagementFact(new Record<EngagementCommitted>(new EngagementCommitted(
			engagementId,
			RunState.PlayerFleetUnitId,
			new[] { "pirate-a", RunState.PlayerFleetUnitId })));

		Assert.False(run.IsBattleLaunching);
		using var battle = run.CreateActiveBattleOrchestrator();
		Assert.Equal(0, battle.MovePreview.BuildCount);
	}

	[Fact]
	public void MismatchedCommit_FallsBackToSynchronousBuild()
	{
		using var run = RunState.CreateNewRun(42);
		FundHazardPay(run);
		ReachPlayerContact(run, "pirate-a");

		run.ReceiveEngagementFact(new Record<EngagementCommitted>(new EngagementCommitted(
			"engagement-other",
			RunState.PlayerFleetUnitId,
			new[] { "pirate-a", RunState.PlayerFleetUnitId })));

		Assert.False(run.IsBattleLaunching);
		Assert.Equal("engagement-other", run.ActiveBattle!.Id);
		using var battle = run.CreateActiveBattleOrchestrator();
		Assert.Equal(0, battle.MovePreview.BuildCount);
	}

	[Fact]
	public void EngageWithDeployment_FieldsAndPaysOnlyDeployedPilots()
	{
		using var run = RunState.CreateNewRun(42);
		var crewed = run.PilotRegistry.All.Where(pilot => pilot.AssignedShipId is not null).ToArray();
		Assert.True(crewed.Length > 1);
		FundHazardPay(run);
		var creditsBefore = run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.Credits);
		ReachPlayerContact(run, "pirate-a");

		run.StarSystem.PlayerAgent!.TryEnqueue(
			[new EngageAction(RunState.PlayerFleetUnitId, [crewed[0].Id])]);
		run.StarSystem.AdvanceClock();
		Assert.True(SpinWait.SpinUntil(() => !run.IsBattleLaunching, TimeSpan.FromSeconds(30)));
		run.CompleteBattleLaunch();

		Assert.Equal(
			[crewed[0].AssignedShipId!],
			run.ActiveBattle!.Spawns.Where(spawn => spawn.Team == GrimSpace.Units.Enums.ETeam.Player).Select(spawn => spawn.Ship.Id));
		Assert.Equal(
			creditsBefore - HazardPayrollAccounting.HazardPayCreditsFor(crewed[0]),
			run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.Credits));
		Assert.Equal([crewed[0].Id], run.PilotRegistry.LastDeployment);
	}

	[Fact]
	public void EngageWithChangedDeployment_OpensMatchingPreparedBattle()
	{
		using var run = RunState.CreateNewRun(42);
		var crewed = run.PilotRegistry.All.Where(pilot => pilot.AssignedShipId is not null).ToArray();
		Assert.True(crewed.Length > 1);
		FundHazardPay(run);
		ReachPlayerContact(run, "pirate-a");
		run.PreparePendingBattle([crewed[1].Id]);
		run.PreparePendingBattle([crewed[0].Id]);

		run.StarSystem.PlayerAgent!.TryEnqueue(
			[new EngageAction(RunState.PlayerFleetUnitId, [crewed[0].Id])]);
		run.StarSystem.AdvanceClock();
		Assert.True(SpinWait.SpinUntil(() => !run.IsBattleLaunching, TimeSpan.FromSeconds(30)));
		run.CompleteBattleLaunch();

		Assert.Equal(
			[crewed[0].AssignedShipId!],
			run.ActiveBattle!.Spawns.Where(spawn => spawn.Team == ETeam.Player).Select(spawn => spawn.Ship.Id));
		using var battle = run.CreateActiveBattleOrchestrator(start: false);
		Assert.NotEqual(EBattlePhase.Preloaded, battle.Phase);
		Assert.NotEqual(EBattlePhase.Resolving, battle.Phase);
		if (battle.Phase == EBattlePhase.PlayerTurn)
		{
			Assert.Equal(1, battle.MovePreview.BuildCount);
			battle.MovePreview.GetPaths(battle.PlayerAgent.Sim, battle.PlayerId);
			Assert.Equal(1, battle.MovePreview.BuildCount);
		}
		else
		{
			Assert.Equal(EBattlePhase.Replaying, battle.Phase);
			Assert.NotNull(battle.PendingReplay);
		}
	}

	[Fact]
	public void EngageWithInvalidDeployment_IsIllegal()
	{
		using var run = RunState.CreateNewRun(42);
		var crewed = run.PilotRegistry.All.First(pilot => pilot.AssignedShipId is not null);
		ReachPlayerContact(run, "pirate-a");
		var map = run.StarSystem.Map;

		Assert.False(EngageDef.Instance.IsLegal(
			new EngageAction(RunState.PlayerFleetUnitId, []), map, new ActorRuntime()));
		Assert.False(EngageDef.Instance.IsLegal(
			new EngageAction(RunState.PlayerFleetUnitId, [crewed.Id, crewed.Id]), map, new ActorRuntime()));
		Assert.False(EngageDef.Instance.IsLegal(
			new EngageAction(RunState.PlayerFleetUnitId, ["missing-pilot"]), map, new ActorRuntime()));
		Assert.True(EngageDef.Instance.IsLegal(
			new EngageAction(RunState.PlayerFleetUnitId, [crewed.Id]), map, new ActorRuntime()));
	}

	private static void FundHazardPay(RunState run) =>
		Assert.True(
			run.StarSystem.Map.PlayerResources.TryApply(
				ResourceBundle.Of(
					ResourceId.Credits,
					StrategicEconomyConfig.HazardPayCreditsPerPilot * 4)));

	private static void ReachPlayerContact(RunState run, string pirateId)
	{
		var map = run.StarSystem.Map;
		AddPirate(map, pirateId);
		new SetEngagementIntentEffect(RunState.PlayerFleetUnitId, pirateId)
			.Apply(map, new ActorRuntime(), RunState.PlayerFleetUnitId);
		new SetTravelTargetEffect(
			RunState.PlayerFleetUnitId,
			TravelTarget.Fleet(pirateId, EContactIntent.Engagement))
			.Apply(map, new ActorRuntime(), RunState.PlayerFleetUnitId);
		run.StarSystem.CommitSetup(new ReachContactAction(RunState.PlayerFleetUnitId, pirateId));
		Assert.True(EngagementQueries.TryGetPendingPlayerEngagement(map, RunState.PlayerFleetUnitId, out _));
	}

	private static EngagementCommitted CommitPlayerEngagement(RunState run)
	{
		Assert.True(
			run.StarSystem.Map.PlayerResources.TryApply(
				ResourceBundle.Of(
					ResourceId.Credits,
					StrategicEconomyConfig.HazardPayCreditsPerPilot * 4)));
		AddPirate(run.StarSystem.Map, "pirate-a");
		PrepareAwaitingDecision(run.StarSystem.Map, "pirate-a");
		run.StarSystem.PlayerAgent!.TryEnqueue([new EngageAction(RunState.PlayerFleetUnitId)]);
		run.StarSystem.AdvanceClock();
		Assert.True(EngagementQueries.TryGetCommittedPlayerEngagement(
			run.StarSystem.Map,
			RunState.PlayerFleetUnitId,
			out var committed));
		return new EngagementCommitted(
			committed.EngagementId,
			committed.InitiatorUnitId,
			committed.ParticipantUnitIds);
	}

	private static void PrepareAwaitingDecision(StarMap map, string pirateId)
	{
		new SetEngagementIntentEffect(RunState.PlayerFleetUnitId, pirateId)
			.Apply(map, new ActorRuntime(), RunState.PlayerFleetUnitId);
		new ReachContactEffect(RunState.PlayerFleetUnitId, pirateId)
			.Apply(map, new ActorRuntime(), RunState.PlayerFleetUnitId);
	}

	private static void AddPirate(StarMap map, string pirateId, Coord? position = null) =>
		map.FleetRegistry.Add(StarSystemTestHarness.CreatePirateFleet(
			pirateId,
			position ?? new Coord(4, 0, 0),
			GrimSpace.World.Factions.EFaction.Pirates));
}
