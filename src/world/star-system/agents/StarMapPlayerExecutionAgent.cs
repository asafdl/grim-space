using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Presentation.Diagnostics;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Agents;

public sealed class StarMapPlayerExecutionAgent
	: SimulationExecutionAgent<StarMap, ActorRuntime>,
		IImmediateActionSink
{
	private readonly Func<Simulation<StarMap, ActorRuntime>> _createSimulation;
	private readonly Func<StarMap> _anchorWorld;
	private readonly Func<string, ActorRuntime> _runtimeFor;
	private readonly Func<string, Coord> _committedPositionOf;
	private readonly IPathfinder _pathfinder;
	private readonly PursuitPlanner _pursuitPlanner;
	private IActionBatchWriter? _immediateWriter;
	private bool _committed;
	private IAction? _pendingAction;

	public StarMapPlayerExecutionAgent(
		Func<Simulation<StarMap, ActorRuntime>> createSimulation,
		Func<StarMap> anchorWorld,
		Func<string, ActorRuntime> runtimeFor,
		Func<string, Coord> committedPositionOf,
		IPathfinder pathfinder)
	{
		_createSimulation = createSimulation;
		_anchorWorld = anchorWorld;
		_runtimeFor = runtimeFor;
		_committedPositionOf = committedPositionOf;
		_pathfinder = pathfinder;
		_pursuitPlanner = new PursuitPlanner(anchorWorld, runtimeFor, pathfinder);
	}

	public new Simulation<StarMap, ActorRuntime> Sim { get; private set; } = null!;

	public bool HasPendingAction => _pendingAction is not null;

	internal bool PendingActionSkipsStrategicAdvance() =>
		_pendingAction is FetchMerchantCatalogAction
			or PurchaseAction
			or PurchaseCoreAction
			or InstallCoreAction
			or ScrapCoresAction
			or HirePilotAction
			or AcceptContractAction
			or DeclineContractAction
			or CompleteDeliveryFacilityLegAction;

	public MoveAction? PendingMove => _pendingAction as MoveAction;

	public PendingCourse? PendingCourse => _pendingAction switch
	{
		MoveAction move => new PendingCourse(move.Destination, move.Path),
		PursueContactAction pursue => new PendingCourse(
			pursue.Destination,
			pursue.Path,
			pursue.Target is FleetContactTarget
				? ECourseDestinationKind.Intercept
				: ECourseDestinationKind.Move),
		_ => null,
	};

	public bool IsPlanning => _canWork && !_committed;

	public bool CanUndo => false;

	internal bool IsCommittedForDiagnostics => _committed;

	internal bool CanWorkForDiagnostics => _canWork;

	public event Action? PlanningChanged;

	internal void BindImmediateWriter(IActionBatchWriter writer)
	{
		ArgumentNullException.ThrowIfNull(writer);
		_immediateWriter = writer;
	}

	public CourseCommandResult TryQueueMove(Coord destination)
	{
		if (_committed || !_canWork || _actorId is null)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed(
				ActionLegalityDiagnostics.DescribeAgentBlocked(this),
				destination,
				this);
			return new CourseCommandResult.Unreachable();
		}

		var anchorWorld = _anchorWorld();
		var unit = anchorWorld.FleetRegistry.FleetOf(_actorId);
		var (origin, _) = unit.State.PositionAt(
			anchorWorld,
			_runtimeFor(_actorId).CachedPath,
			0f);
		var result = _pathfinder.FindPath(origin, destination);
		if (result is not PathfindingResult.Found found)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed("no_path", destination, this);
			return new CourseCommandResult.Unreachable();
		}

		if (found.Path.TotalLength <= 0)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed("already_at_destination", destination, this);
			return new CourseCommandResult.Unreachable();
		}

		if (TryEnqueue([new MoveAction(_actorId, _actorId, destination, found.Path)]))
		{
			StarMapPresentationDiagnostics.LogCourseQueued("move", destination, this);
			return new CourseCommandResult.Queued(found.Path);
		}

		return new CourseCommandResult.Unreachable();
	}

	public CourseCommandResult TryQueueWreckContact(string contractId)
	{
		if (_committed || !_canWork || _actorId is null)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed(
				ActionLegalityDiagnostics.DescribeAgentBlocked(this),
				null,
				this);
			return new CourseCommandResult.Unreachable();
		}

		var anchorWorld = _anchorWorld();
		var runtime = _runtimeFor(_actorId);
		var reach = new ReachWreckageAction(_actorId, contractId);
		if (ReachWreckageDef.Instance.IsLegal(reach, anchorWorld, runtime))
		{
			if (TryEnqueue([reach]))
			{
				StarMapPresentationDiagnostics.LogActionQueued(reach, this);
				var committed = _committedPositionOf(_actorId);
				return new CourseCommandResult.Queued(
					TransitPath.FromPoints([committed], [1.0]));
			}

			return new CourseCommandResult.Unreachable();
		}

		if (!anchorWorld.ContractRegistry.TryGet(contractId, out var contract)
			|| contract.Objective is not WreckageObjective wreckage)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed("invalid_wreckage_contract", null, this);
			return new CourseCommandResult.Unreachable();
		}

		var destination = wreckage.Position;
		var origin = _committedPositionOf(_actorId);
		var result = _pathfinder.FindPath(origin, destination);
		if (result is not PathfindingResult.Found found)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed("no_path", destination, this);
			return new CourseCommandResult.Unreachable();
		}

		if (found.Path.TotalLength <= 0)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed("already_at_wreck", destination, this);
			return new CourseCommandResult.Unreachable();
		}

		var pursue = new PursueContactAction(
			_actorId,
			new WreckContactTarget(contractId),
			destination,
			found.Path,
			EContactIntent.WreckInvestigation);
		if (TryEnqueue([pursue]))
		{
			StarMapPresentationDiagnostics.LogCourseQueued("pursue_wreck", destination, this);
			return new CourseCommandResult.Queued(found.Path);
		}

		return new CourseCommandResult.Unreachable();
	}

	public CourseCommandResult TryQueuePursueFleet(string targetUnitId)
	{
		if (_committed || !_canWork || _actorId is null)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed(
				ActionLegalityDiagnostics.DescribeAgentBlocked(this),
				null,
				this);
			return new CourseCommandResult.Unreachable();
		}

		var anchorWorld = _anchorWorld();
		if (!anchorWorld.FleetRegistry.TryGet(_actorId, out var initiator)
			|| !anchorWorld.FleetRegistry.TryGet(targetUnitId, out var target)
			|| target.State.Type == EType.PlayerFleet)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed("invalid_pursue_fleet_target", null, this);
			return new CourseCommandResult.Unreachable();
		}

		var intent = ResolveFleetContactIntent(anchorWorld, _actorId, target);
		var course = _pursuitPlanner.PlanInterceptCourse(_actorId, targetUnitId, intent);
		if (course is null)
		{
			StarMapPresentationDiagnostics.LogMoveQueueFailed("no_intercept_path", null, this);
			return new CourseCommandResult.Unreachable();
		}

		var pursue = new PursueContactAction(
			_actorId,
			new FleetContactTarget(targetUnitId),
			course.Destination,
			course.Path,
			intent);
		if (TryEnqueue([pursue]))
		{
			StarMapPresentationDiagnostics.LogCourseQueued("pursue_fleet", course.Destination, this);
			return new CourseCommandResult.Queued(course.Path);
		}

		return new CourseCommandResult.Unreachable();
	}

	private static EContactIntent ResolveFleetContactIntent(
		StarMap world,
		string actorId,
		Fleet target)
	{
		if (target.State.SourceContractId is { } contractId
			&& world.ContractRegistry.TryGetState(contractId, out var state)
			&& state is DeliveryContractState deliveryState
			&& deliveryState.Status == EContractStatus.Active
			&& deliveryState.HolderUnitId == actorId
			&& world.ContractRegistry.TryGet(contractId, out var contract)
			&& contract.Objective is DeliveryObjective delivery
			&& delivery.Route.Legs[deliveryState.Progress.CurrentLegIndex]
				is SpaceMeetingDeliveryLeg meeting
			&& meeting.MeetingId == target.State.Id)
			return EContactIntent.DeliveryMeeting;

		if (target.State.SourceContractId is { } leadContractId
			&& world.ContractRegistry.TryGetState(leadContractId, out var leadState)
			&& leadState is LeadContractState lead
			&& lead.Status == EContractStatus.Active
			&& lead.HolderUnitId == actorId
			&& world.ContractRegistry.TryGet(leadContractId, out var leadContract)
			&& leadContract.Objective is BlackMarketSaleObjective sale
			&& sale.Destination is BlackMarketSpaceMeetingDestination leadMeeting
			&& leadMeeting.MeetingId == target.State.Id)
			return EContactIntent.BlackMarketMeeting;

		return EContactIntent.Engagement;
	}

	public bool TryEnqueue(IReadOnlyList<IAction> actions)
	{
		if (actions.Count != 1)
		{
			if (actions.Count > 0)
				StarMapPresentationDiagnostics.LogActionRejected(actions[0], "invalid_batch", this);
			return false;
		}

		var action = actions[0];
		if (_committed || !_canWork)
		{
			StarMapPresentationDiagnostics.LogActionRejected(
				action,
				ActionLegalityDiagnostics.DescribeAgentBlocked(this),
				this);
			return false;
		}

		Sim = _createSimulation();
		if (!Sim.TryEnqueue(action))
		{
			var reason = ActionLegalityDiagnostics.DescribeIllegality(
				action,
				Sim.World,
				Sim.RuntimeFor(action.ActorId));
			StarMapPresentationDiagnostics.LogActionRejected(action, reason, this);
			return false;
		}

		_pendingAction = action;
		NotifyPlanningChanged();
		StarMapPresentationDiagnostics.LogActionQueued(action, this);
		return true;
	}

	public bool Undo() => false;

	public bool Commit() => CommitTo(Writer);

	public bool CommitImmediately() => CommitTo(_immediateWriter);

	private bool CommitTo(IActionBatchWriter? writer)
	{
		if (_pendingAction is null)
			return false;

		if (_committed || !_canWork || writer is null)
		{
			StarMapPresentationDiagnostics.LogCommitSkipped(
				_committed
					? "already_committed"
					: !_canWork
						? "agent_not_working"
						: "writer_not_bound",
				this);
			return false;
		}

		var action = _pendingAction;
		_pendingAction = null;
		_committed = true;
		Publish([action], writer);
		NotifyPlanningChanged();
		StarMapPresentationDiagnostics.LogActionCommitted(action, this);
		return true;
	}

	protected override bool PublishOnActivate => false;

	protected override void ProduceActionsJob(Simulation<StarMap, ActorRuntime> simulation)
	{
		_committed = false;
		_pendingAction = null;
		Sim = simulation;
		NotifyPlanningChanged();
	}

	private void NotifyPlanningChanged() => PlanningChanged?.Invoke();
}
