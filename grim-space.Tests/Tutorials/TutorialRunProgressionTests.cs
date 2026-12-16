using GrimSpace.Run;
using GrimSpace.Run.Persistence;
using GrimSpace.Education;
using GrimSpace.Tutorials;
using GrimSpace.Tests.World.StarSystem;
using GrimSpace.Tests.World.StarSystem.Traffic;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Objectives;
using GrimSpace.World.StarSystem.Contracts.Generation;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Tests.Tutorials;

[IntegrationTestSuite]
public sealed class TutorialRunProgressionTests(StarMapFixture maps)
{
	[Fact]
	public void DealerPayment_SurvivesRestoreAndSettlesOnce()
	{
		var registry = PersistenceRegistry.CreateDefault();
		using var run = State.CreateNewRun(42, tutorialsEnabled: true);
		Assert.False(run.TryConsumeOpening());
		Assert.NotNull(run.TutorialState!.BeatAContractId);
		Assert.Equal(0, run.Statistics.CreditsEarned);
		using var pending = State.FromSnapshot(run.CaptureSnapshot(registry), registry);
		var wallet = pending.StarSystem.Map.PlayerResources;
		Assert.Equal(StrategicEconomyConfig.StartingCredits + 850, wallet.GetBalance(ResourceId.Credits));
		Assert.True(pending.TryCollectDealerPayment());
		Assert.False(pending.TryCollectDealerPayment());
		Assert.Equal(StrategicEconomyConfig.StartingCredits, wallet.GetBalance(ResourceId.Credits));

		using var settled = State.FromSnapshot(pending.CaptureSnapshot(registry), registry);
		Assert.False(settled.TryCollectDealerPayment());
		Assert.False(settled.TryConsumeOpening());
		Assert.Equal(StrategicEconomyConfig.StartingCredits, settled.StarSystem.Map.PlayerResources.GetBalance(ResourceId.Credits));
	}

	[Fact]
	public void EnablingTutorialsLater_DoesNotFundOrCollectDealerPayment()
	{
		using var run = State.CreateNewRun(42, tutorialsEnabled: false);
		Assert.True(run.TryConsumeOpening());
		Assert.False(run.TryCollectDealerPayment());
		run.ConfigureTutorials(true);
		Assert.False(run.TryCollectDealerPayment());
		Assert.Equal(StrategicEconomyConfig.StartingCredits, run.StarSystem.Map.PlayerResources.GetBalance(ResourceId.Credits));
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(1, 0)]
	[InlineData(2, 0)]
	[InlineData(3, 0)]
	[InlineData(4, 0)]
	[InlineData(5, 5)]
	public void BattleCheckpointExcludesUncommittedTutorialProgress(int stepIndex, int expected)
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		using var orchestrator = StarSystemOrchestrator.FromMap(map, State.PlayerFleetUnitId);
		var state = new TutorialState();
		using var controller = new TutorialController(orchestrator, state);
		var targets = new[]
		{
			FirstBattleTutorial.ShieldApproachTargetId,
			FirstBattleTutorial.ShieldShotTargetId,
			FirstBattleTutorial.UndoTargetId,
			FirstBattleTutorial.FindKillTargetId,
			FirstBattleTutorial.ExecuteTargetId,
			FirstBattleTutorial.GoodLuckPilot,
		};
		var flow = new TutorialFlow(
			FirstBattleTutorial.Id,
			targets.Select(target => new TutorialStep(
				target, new TutorialDialogContent("Test", "Test"))).ToArray());
		Assert.True(controller.TryStartFlow(flow));
		state.ActiveStepIndex = stepIndex;

		Assert.Equal(expected, controller.BattleCheckpointStepIndex);
		Assert.Equal(stepIndex, state.ActiveStepIndex);
	}

	[Fact]
	public void CreateNewRun_WithTutorialsEnabled_CreatesBeatA()
	{
		using var run = State.CreateNewRun(42, tutorialsEnabled: true);

		Assert.NotNull(run.Tutorials);
		Assert.NotNull(run.TutorialState!.BeatAContractId);
		Assert.Single(
			run.StarSystem.Map.ContractRegistry.Pending,
			contract => contract.IsStoryObjective && contract.Objective is HuntObjective);
		var contact = Assert.Single(run.StarSystem.Map.PointsOfInterest
			.SelectMany(poi => poi.OperatorTemporaryRoles
				.Assignments(EFacilityOperatorRole.StoryContact)));
		Assert.Equal([run.TutorialState.BeatAContractId], contact.SourceIds);
	}

	[Fact]
	public void ConfigureTutorials_On_AfterGeneratedContracts_ClearsPendingBoard()
	{
		using var run = State.CreateNewRun(42, tutorialsEnabled: false);
		run.StarSystem.AdvanceTicks(ContractBoardConfig.DefaultCadenceTicks);
		Assert.True(run.StarSystem.Map.ContractRegistry.CountPendingGeneratedStandard() > 0);

		run.ConfigureTutorials(true);

		var pending = run.StarSystem.Map.ContractRegistry.Pending.ToList();
		Assert.Single(pending);
		Assert.True(pending[0].IsStoryObjective);
		Assert.NotNull(run.TutorialState!.BeatAContractId);
		Assert.Equal(run.TutorialState.BeatAContractId, pending[0].Id);
	}

	[Fact]
	public void CreateNewRun_WithTutorialsDisabled_CreatesNoTutorialDomain()
	{
		using var run = State.CreateNewRun(42, tutorialsEnabled: false);

		Assert.Null(run.Tutorials);
		Assert.Null(run.TutorialState);
		Assert.DoesNotContain(
			run.StarSystem.Map.ContractRegistry.Pending,
			contract => contract.IsStoryObjective);
	}

	[Fact]
	public void NewRun_WithTutorialsDisabled_DoesNotAddFirstContractStoryObjective()
	{
		using var run = State.CreateNewRun(42, tutorialsEnabled: false);

		Assert.DoesNotContain(
			run.StarSystem.Map.StoryObjectives.Active,
			objective => objective.Id == StoryObjective.FirstContractId);
	}

	[Fact]
	public void NewRun_WithTutorialsEnabled_AddsFirstContractStoryObjective()
	{
		using var run = State.CreateNewRun(42, tutorialsEnabled: true);
		var administrativeCoreId = run.StarSystem.Map.Blueprint.SupplyPlan.AdministrativePoiId;

		Assert.Contains(
			run.StarSystem.Map.StoryObjectives.Active,
			objective => objective.Id == StoryObjective.FirstContractId
				&& objective.Summary.Contains(
					$"[url=\"{administrativeCoreId}\"]Administrative Core[/url]",
					StringComparison.Ordinal));
	}

	[Fact]
	public void InitializeBeatProgression_IsIdempotent()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		using var orchestrator = StarSystemOrchestrator.FromMap(map, State.PlayerFleetUnitId);
		using var controller = new TutorialController(orchestrator, new TutorialState());

		controller.InitializeBeatProgression();
		controller.InitializeBeatProgression();

		Assert.Single(orchestrator.Map.ContractRegistry.Pending);
	}

	[Fact]
	public void Reconcile_AfterBeatACompleted_OffersBeatB()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		using var orchestrator = StarSystemOrchestrator.FromMap(map, State.PlayerFleetUnitId);
		var beatAId = TutorialBeatContracts.OfferBeatA(orchestrator.Map)!;
		orchestrator.Map.ContractRegistry.Activate(new ContractState(
			beatAId,
			EContractStatus.Completed,
			1,
			State.PlayerFleetUnitId));

		using var controller = new TutorialController(
			orchestrator,
			new TutorialState { BeatAContractId = beatAId });
		controller.ReconcileBeatTransitions();

		Assert.NotNull(controller.State.BeatBContractId);
		Assert.True(orchestrator.Map.ContractRegistry.IsPending(controller.State.BeatBContractId));
		Assert.Contains(
			orchestrator.Map.StoryObjectives.Active,
			objective => objective.RequiredContractId == controller.State.BeatBContractId);
		var contact = Assert.Single(orchestrator.Map.PointsOfInterest
			.SelectMany(poi => poi.OperatorTemporaryRoles
				.Assignments(EFacilityOperatorRole.StoryContact)));
		Assert.Equal([controller.State.BeatBContractId], contact.SourceIds);
	}

	[Fact]
	public void BeatBObjective_CompletesWhenBeatBIsAccepted()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		using var orchestrator = StarSystemOrchestrator.FromMap(map, State.PlayerFleetUnitId);
		var beatAId = TutorialBeatContracts.OfferBeatA(orchestrator.Map)!;
		orchestrator.Map.ContractRegistry.Activate(new ContractState(
			beatAId,
			EContractStatus.Completed,
			1,
			State.PlayerFleetUnitId));
		using var controller = new TutorialController(
			orchestrator,
			new TutorialState { BeatAContractId = beatAId });
		controller.EnsureContractObservation();
		controller.ReconcileBeatTransitions();
		var beatBId = Assert.IsType<string>(controller.State.BeatBContractId);

		Assert.Contains(
			orchestrator.Map.StoryObjectives.Active,
			objective => objective.RequiredContractId == beatBId);
		orchestrator.CommitSetup(new AcceptContractAction(
			State.PlayerFleetUnitId,
			beatBId));

		Assert.DoesNotContain(
			orchestrator.Map.StoryObjectives.Active,
			objective => objective.RequiredContractId == beatBId);
		Assert.Empty(orchestrator.Map.PointsOfInterest
			.SelectMany(poi => poi.OperatorTemporaryRoles
				.Assignments(EFacilityOperatorRole.StoryContact)));
	}

	[Fact]
	public void OfferBeatB_AfterHuntCompletion_AddsDeliveryAtStorage()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		using var orchestrator = StarSystemOrchestrator.FromMap(map, State.PlayerFleetUnitId);
		using var controller = new TutorialController(orchestrator, new TutorialState());
		controller.InitializeBeatProgression();
		var huntId = orchestrator.Map.ContractRegistry.Pending.Single().Id;
		orchestrator.Map.ContractRegistry.Activate(new ContractState(
			huntId,
			EContractStatus.Completed,
			1,
			State.PlayerFleetUnitId));

		TutorialBeatContracts.OfferBeatB(orchestrator.Map);

		var delivery = orchestrator.Map.ContractRegistry.Pending
			.Single(contract => contract.Objective is DeliveryObjective);
		Assert.Equal(
			map.Blueprint.SupplyPlan.StoragePoiId,
			Assert.IsType<DeliveryObjective>(delivery.Objective).PickupPoiId);
		Assert.True(delivery.IsStoryObjective);
		Assert.False(delivery.AllowsDecline);
	}

	[Fact]
	public void ReconcileFromWorldState_CompletesStaleFirstBattleFlowWhenBeatAIsDone()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, State.PlayerFleetUnitId);
		using var orchestrator = StarSystemOrchestrator.FromMap(map, State.PlayerFleetUnitId);
		var beatAId = TutorialBeatContracts.OfferBeatA(orchestrator.Map)!;
		var state = new TutorialState { BeatAContractId = beatAId };
		using var controller = new TutorialController(orchestrator, state);
		controller.TryStartFlow(TutorialTestFlows.MinimalFirstBattleFlow());
		Assert.True(controller.IsActive);

		orchestrator.Map.ContractRegistry.Activate(new ContractState(
			beatAId,
			EContractStatus.Completed,
			1,
			State.PlayerFleetUnitId));
		controller.ReconcileFromWorldState(cancelBattleFlowWhenOffBattlefield: true);

		Assert.False(controller.IsActive);
		Assert.True(state.IsFlowCompleted(FirstBattleTutorial.Id));
	}
}
