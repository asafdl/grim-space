using GrimSpace.Math.Grid;
using GrimSpace.Run;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Encounter;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Tests.World.StarSystem.Contracts;
using GrimSpace.Tests.World.StarSystem.Traffic;
using RunState = GrimSpace.Run.State;
using GrimSpace.Tests.World.StarSystem;

namespace GrimSpace.Tests.World.StarSystem.Engagement;

[StarSystemTestSuite]
public sealed class PursueContactCommandTests(StarMapFixture maps)
{
	[Fact]
	public void TryQueuePursueFleet_QueuesCourseWithoutMutatingLiveMap()
	{
		var orchestrator = CreateScenario();
		var pirateId = orchestrator.Map.FleetRegistry.All
			.Single(unit => unit.State.Type == EType.PirateFleet)
			.State.Id;

		var result = orchestrator.PlayerAgent!.TryQueuePursueFleet(pirateId);

		Assert.IsType<CourseCommandResult.Queued>(result);
		Assert.NotNull(orchestrator.PlayerAgent.PendingCourse);
		Assert.Equal(
			orchestrator.CommittedPositionOf(pirateId),
			orchestrator.PlayerAgent.PendingCourse!.Destination);
		Assert.Null(EngagementAssertions.Hunting(orchestrator.Map.StateOf(RunState.PlayerFleetUnitId)));
	}

	[Fact]
	public void TryQueuePursueFleet_RejectsPlayerFleetTarget()
	{
		var orchestrator = CreateScenario();
		var result = orchestrator.PlayerAgent!.TryQueuePursueFleet(RunState.PlayerFleetUnitId);
		Assert.IsType<CourseCommandResult.Unreachable>(result);
	}

	[Fact]
	public void TryQueuePursueFleet_RejectsTrafficFleet()
	{
		using var orchestrator = CreateScenario();
		var traffic = orchestrator.Map.FleetRegistry.All
			.First(fleet => fleet.State.Type == EType.CargoShuttle);

		var result = orchestrator.PlayerAgent!.TryQueuePursueFleet(traffic.State.Id);

		Assert.IsType<CourseCommandResult.Unreachable>(result);
		Assert.Null(orchestrator.PlayerAgent.PendingCourse);
		Assert.Null(orchestrator.Map.StateOf(RunState.PlayerFleetUnitId).CurrentEngagement);
	}

	[Theory]
	[InlineData(false, EContactIntent.DeliveryMeeting)]
	[InlineData(true, EContactIntent.BlackMarketMeeting)]
	public void TryQueuePursueFleet_AllowsActiveSpaceMeeting(bool blackMarket, EContactIntent intent)
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, RunState.PlayerFleetUnitId);
		Contract contract;
		string meetingId;
		if (blackMarket)
		{
			contract = ContractFactory.Build(
				map,
				"lead-space-contact",
				EContractKind.Lead,
				new LeadCreateArgs(
					ELeadKind.BlackMarketSale,
					new ContractNarrative("Quiet Opportunity", "A seller is available."),
					300,
					SpaceMeetingChance: 1));
			Assert.True(map.ContractRegistry.TryAdd(contract));
			meetingId = ((BlackMarketSpaceMeetingDestination)
				((BlackMarketSaleObjective)contract.Objective).Destination).MeetingId;
		}
		else
		{
			contract = ContractFactory.Create(
				map,
				EContractKind.Delivery,
				new DeliveryCreateArgs(
					EDangerLevel.Moderate,
					ContractNarrative.ForDelivery("Delivery", "Cargo.", "Received."),
					PickupPoiId: map.Blueprint.SupplyPlan.StoragePoiId,
					Generation: new DeliveryGenerationConfig(2, spaceMeetingChance: 1)));
			meetingId = ((SpaceMeetingDeliveryLeg)
				((DeliveryObjective)contract.Objective).Route.Legs[0]).MeetingId;
		}

		using var orchestrator = StarSystemTestHarness.CreatePlayerOrchestrator(
			maps, RunState.PlayerFleetUnitId, 42, map: map);
		if (blackMarket)
		{
			ContractActionTestContext.ActivateSale(map, RunState.PlayerFleetUnitId, contract.Id);
			orchestrator.RefreshPlayerAgent();
		}
		else
		{
			orchestrator.CommitSetup(ContractActionTestContext.Accept(
				map, RunState.PlayerFleetUnitId, contract.Id));
		}

		var result = orchestrator.PlayerAgent!.TryQueuePursueFleet(meetingId);

		Assert.IsType<CourseCommandResult.Queued>(result);
		Assert.True(orchestrator.PlayerAgent.Sim.World.StateOf(RunState.PlayerFleetUnitId)
			.TravelTarget.MatchesFleet(meetingId, intent));
	}

	[Fact]
	public void TryQueuePursueFleet_MovingTarget_QueuesPredictedInterceptCourse()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, RunState.PlayerFleetUnitId);
		var player = map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);
		player.State.Travel = new FleetTravel.AtRest(new Coord(10, 0, 20));
		map.FleetRegistry.Add(StarSystemTestHarness.CreatePirateFleet(
			"pirate-a",
			new Coord(20, 0, 20),
			GrimSpace.World.Factions.EFaction.Pirates));
		var orchestrator = StarSystemTestHarness.CreatePlayerOrchestrator(
			maps,
			RunState.PlayerFleetUnitId,
			42,
			map: map);
		var pirateDestination = new Coord(80, 0, 20);
		orchestrator.CommitSetup(new MoveAction(
			"pirate-a",
			"pirate-a",
			pirateDestination,
			TransitPath.FromPoints(
				[new Coord(20, 0, 20), pirateDestination],
				[1.0, 1.0])));

		var clickedPosition = orchestrator.CommittedPositionOf("pirate-a");
		var result = orchestrator.PlayerAgent!.TryQueuePursueFleet("pirate-a");

		Assert.IsType<CourseCommandResult.Queued>(result);
		Assert.NotNull(orchestrator.PlayerAgent.PendingCourse);
		Assert.NotEqual(clickedPosition, orchestrator.PlayerAgent.PendingCourse!.Destination);
		Assert.True(orchestrator.PlayerAgent.PendingCourse.Destination.X > clickedPosition.X);

		var interceptDestination = orchestrator.PlayerAgent.PendingCourse.Destination;
		orchestrator.AdvanceTick();

		var playerState = orchestrator.Map.StateOf(RunState.PlayerFleetUnitId);
		Assert.Equal(interceptDestination, playerState.Journey().Destination);

		for (var tick = 0;
			tick < 30 && playerState.CurrentEngagement?.Phase != EEngagementPhase.AwaitingDecision;
			tick++)
			orchestrator.AdvanceTick();

		Assert.Equal(EEngagementPhase.AwaitingDecision, playerState.CurrentEngagement?.Phase);
	}

	private StarSystemOrchestrator CreateScenario()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, RunState.PlayerFleetUnitId);
		map.FleetRegistry.Add(StarSystemTestHarness.CreatePirateFleet(
			"pirate-a",
			new Coord(20, 0, 20),
			GrimSpace.World.Factions.EFaction.Pirates));
		return StarSystemTestHarness.CreatePlayerOrchestrator(maps, RunState.PlayerFleetUnitId, 42, map: map);
	}
}
