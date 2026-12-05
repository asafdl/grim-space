using GrimSpace.Battle.Objectives;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.World.StarSystem.Agents;
using GrimSpace.World.StarSystem.Generation;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.PilotCapabilities;
using GrimSpace.World.StarSystem.Presentation.Diagnostics;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Events;
using GrimSpace.World.StarSystem.Ids;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Objectives;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Run.Persistence;
using BattleUnitType = GrimSpace.Units.Enums.EType;

namespace GrimSpace.World.StarSystem;

public sealed class StarSystemOrchestrator : IDisposable
{
	private readonly Engine<StarMap, ActorRuntime> _engine;
	private readonly ContactMonitor _contactMonitor;
	private readonly ActionBatchSink _actionSink = new();
	private readonly ActionBatchSink _immediateActionSink = new();
	private readonly StarMapPlayerExecutionAgent? _playerAgent;
	private readonly List<(TrafficExecutionAgent Agent, string ActorId)> _trafficAgents;
	private readonly List<(AutonomousFleetExecutionAgent Agent, string ActorId)> _autonomousAgents = [];
	private readonly IPathfinder _pathfinder;
	private readonly ContractBoardExecutionAgent _contractBoardAgent;
	private readonly FleetSpawnerExecutionAgent _fleetSpawnerAgent;
	private readonly TravelEconomyExecutionAgent _travelEconomyAgent;
	private readonly SalaryPayrollExecutionAgent _salaryPayrollAgent;
	private readonly WorldEventScheduleExecutionAgent _worldEventScheduleAgent;
	private readonly Queue<IAction> _reactionQueue = [];
	private bool _contractGenerationEnabled = true;
	private readonly IDisposable _storyObjectiveSubscription;
	private readonly IDisposable _engagementResolvedSubscription;
	private readonly IDisposable _deliveryTurnInSubscription;
	private readonly IDisposable _wreckageInvestigationSubscription;
	private readonly IDisposable _resourceTransactionSubscription;
	private readonly IDisposable _fleetMoveSubscription;
	private ESimMode _simMode = (ESimMode)(-1);
	private bool _resolvingInputAction;

	private StarSystemOrchestrator(
		Engine<StarMap, ActorRuntime> engine,
		ContactMonitor contactMonitor,
		string? playerId,
		StarMapPlayerExecutionAgent? playerAgent,
		IReadOnlyList<(TrafficExecutionAgent Agent, string ActorId)> trafficAgents,
		ContractBoardExecutionAgent contractBoardAgent,
		FleetSpawnerExecutionAgent fleetSpawnerAgent,
		TravelEconomyExecutionAgent travelEconomyAgent,
		SalaryPayrollExecutionAgent salaryPayrollAgent,
		WorldEventScheduleExecutionAgent worldEventScheduleAgent,
		IPathfinder pathfinder)
	{
		_engine = engine;
		_contactMonitor = contactMonitor;
		PlayerId = playerId;
		_playerAgent = playerAgent;
		_trafficAgents = [..trafficAgents];
		_pathfinder = pathfinder;
		_contractBoardAgent = contractBoardAgent;
		_fleetSpawnerAgent = fleetSpawnerAgent;
		_travelEconomyAgent = travelEconomyAgent;
		_salaryPayrollAgent = salaryPayrollAgent;
		_worldEventScheduleAgent = worldEventScheduleAgent;
		_immediateActionSink.BatchPublished += OnImmediateBatchPublished;
		_storyObjectiveSubscription = _engine.Subscribe<AcceptContractAction>(OnContractAccepted);
		_engagementResolvedSubscription = _engine.Subscribe<ResolveEngagementAction>(OnEngagementResolved);
		_deliveryTurnInSubscription =
			_engine.Subscribe<Record<DeliveryRouteCompleted>>(OnDeliveryRouteCompleted);
		_wreckageInvestigationSubscription = _engine.Subscribe<InvestigateWreckageAction>(OnWreckageInvestigated);
		_resourceTransactionSubscription =
			_engine.Subscribe<Record<Transaction>>(record => ResourceTransactionCommitted?.Invoke(record.Value));
		_fleetMoveSubscription = _engine.Subscribe<MoveAction>(OnFleetMoved);
		_contractBoardAgent.ReconcilePresentations();
	}

	public event Action? WorldUpdated;
	public event Action<Transaction>? ResourceTransactionCommitted;

	public StarMap Map => _engine.World;

	public int Tick => _engine.Tick;

	public string? PlayerId { get; }

	public StarMapPlayerExecutionAgent? PlayerAgent => _playerAgent;

	public IImmediateActionSink? ImmediatePlayerActions => _playerAgent;

	public ESimMode SimMode => _simMode;

	public bool IsRunning => _simMode == ESimMode.Running;

	public bool IsStepped => _simMode == ESimMode.Stepped;

	public bool IsResolvingInputAction => _resolvingInputAction;

	public bool CanAdvance =>
		_simMode == ESimMode.Running
		&& !Map.WaitingForPlayerInput;

	public bool ContractGenerationEnabled => _contractGenerationEnabled;

	public void SetContractGenerationEnabled(bool enabled) => _contractGenerationEnabled = enabled;

	/// <summary>
	/// Fills the generated contract board immediately (ignores cadence) so a new run
	/// is not empty if the player pauses before the first cadence advance.
	/// </summary>
	public void SeedContractBoard()
	{
		if (!_contractGenerationEnabled)
			return;

		CommitContractBoardActions(forceStandardGeneration: true);
		NotifyWorldUpdated();
	}

	internal void ReconcileContractPresentations() =>
		_contractBoardAgent.ReconcilePresentations();

	public bool TryVisitContractOperator(
		string poiId,
		string facilityId,
		string operatorName) =>
		_contractBoardAgent.TryPauseContractPresentation(poiId, facilityId, operatorName);

	internal IReadOnlyList<StarSystemRuntimeDto> CaptureRuntimeSnapshots(
		PersistenceRegistry registry) =>
		Map.ActorIds
			.Select(actorId => SaveDtoMapper.CaptureRuntime(actorId, RuntimeFor(actorId), registry))
			.ToArray();

	internal void RestoreRuntimeSnapshots(
		IEnumerable<StarSystemRuntimeDto> snapshots,
		PersistenceRegistry registry)
	{
		foreach (var snapshot in snapshots)
			SaveDtoMapper.RestoreRuntime(snapshot, RuntimeFor(snapshot.ActorId), registry);
	}

	public ActorRuntime RuntimeFor(string unitId) => _engine.ActorRuntimes.For(unitId);

	public Coord CommittedPositionOf(string unitId, float tickFraction = 0f) =>
		_contactMonitor.CommittedPositionOf(unitId, tickFraction);

	public IDisposable Subscribe<TEntry>(Action<TEntry> listener)
		where TEntry : ITimelineEntry =>
		_engine.Subscribe(listener);

	public Simulation<StarMap, ActorRuntime> CreateSimulation() => _engine.CreateSimulation();

	public static StarSystemOrchestrator CreateSession(string playerFleetUnitId, int seed = 0)
	{
		ArgumentException.ThrowIfNullOrEmpty(playerFleetUnitId);
		var defaultShipId = Core.Ids.TypedIdGenerator.NextId(UnitTypeSlug.For(BattleUnitType.Fighter));
		return CreateSession(playerFleetUnitId, [defaultShipId], seed);
	}

	public static StarSystemOrchestrator CreateSession(
		string playerFleetUnitId,
		IReadOnlyList<string> playerShipIds,
		int seed = 0,
		Inventory? itemInventory = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(playerFleetUnitId);
		ArgumentNullException.ThrowIfNull(playerShipIds);
		if (playerShipIds.Count == 0)
			throw new ArgumentException("Player fleet must contain at least one ship.", nameof(playerShipIds));
		var map = StarMap.Create(seed, itemInventory);
		AddPlayerFleet(map, playerFleetUnitId, playerShipIds);
		return FromMap(map, playerFleetUnitId);
	}

	public static StarSystemOrchestrator FromMap(StarMap map) =>
		FromMap(map, new CachedPathfinder(new GridPathfinder(map.PathfindingTerrain)), playerId: null);

	public static StarSystemOrchestrator FromMapForRestore(
		StarMap map,
		string? playerId = null) =>
		FromMap(
			map,
			new CachedPathfinder(new GridPathfinder(map.PathfindingTerrain)),
			playerId);

	public static StarSystemOrchestrator FromMap(StarMap map, string playerId) =>
		FromMap(map, new CachedPathfinder(new GridPathfinder(map.PathfindingTerrain)), playerId);

	public static StarSystemOrchestrator FromMap(
		StarMap map,
		IPathfinder pathfinder,
		string? playerId = null)
	{
		var actorRuntimes = new ActorRuntimes<ActorRuntime>();
		if (map.Timeline.Clock.Current == 0)
			map.Timeline.Clock.Set(1);

		foreach (var unit in map.FleetRegistry.All)
		{
			var runtime = actorRuntimes.For(unit.State.Id);
			TransitCache.RebuildIfMissing(unit, runtime, pathfinder);
		}

		actorRuntimes.For(StarSystemActorIds.Contracts);
		actorRuntimes.For(StarSystemActorIds.FleetSpawner);
		actorRuntimes.For(StarSystemActorIds.TravelEconomy);
		actorRuntimes.For(StarSystemActorIds.SalaryPayroll);
		actorRuntimes.For(StarSystemActorIds.WorldEvents);

		var engine = new Engine<StarMap, ActorRuntime>(
			map,
			actorRuntimes,
			rules: StarMapPilotCapabilities.Rules);
		var contactMonitor = new ContactMonitor(engine, pathfinder);
		StarMapPlayerExecutionAgent? playerAgent = null;
		if (playerId is not null)
		{
			playerAgent = new StarMapPlayerExecutionAgent(
				engine.CreateSimulation,
				() => engine.World,
				unitId => engine.ActorRuntimes.For(unitId),
				unitId => contactMonitor.CommittedPositionOf(unitId),
				pathfinder);
		}

		var trafficUnits = map.FleetRegistry.All
			.Where(unit => unit.State.ChoreDockIds.Count > 0)
			.OrderBy(unit => unit.State.Id, StringComparer.Ordinal)
			.ToArray();
		var trafficAgents = trafficUnits
			.Select(unit => (
				new TrafficExecutionAgent(
					() => engine.World,
					unitId => engine.ActorRuntimes.For(unitId),
					pathfinder),
				unit.State.Id))
			.ToArray();

		StarSystemOrchestrator orchestrator = null!;
		var contractBoardAgent = new ContractBoardExecutionAgent(
			() => engine.World,
			id => engine.ActorRuntimes.For(id),
			() => orchestrator.ContractGenerationEnabled);
		var fleetSpawnerAgent = new FleetSpawnerExecutionAgent(
			() => engine.World,
			id => engine.ActorRuntimes.For(id),
			() => orchestrator.ContractGenerationEnabled);
		var travelEconomyAgent = new TravelEconomyExecutionAgent(
			() => engine.World,
			id => engine.ActorRuntimes.For(id),
			() => orchestrator.PlayerId);
		var salaryPayrollAgent = new SalaryPayrollExecutionAgent(
			() => engine.World,
			id => engine.ActorRuntimes.For(id));
		var worldEventScheduleAgent = new WorldEventScheduleExecutionAgent(
			() => engine.World,
			id => engine.ActorRuntimes.For(id));
		orchestrator = new StarSystemOrchestrator(
			engine,
			contactMonitor,
			playerId,
			playerAgent,
			trafficAgents,
			contractBoardAgent,
			fleetSpawnerAgent,
			travelEconomyAgent,
			salaryPayrollAgent,
			worldEventScheduleAgent,
			pathfinder);

		contractBoardAgent.Init(
			StarSystemActorIds.Contracts,
			orchestrator._actionSink.WriterFor(StarSystemActorIds.Contracts));
		fleetSpawnerAgent.Init(
			StarSystemActorIds.FleetSpawner,
			orchestrator._actionSink.WriterFor(StarSystemActorIds.FleetSpawner));
		travelEconomyAgent.Init(
			StarSystemActorIds.TravelEconomy,
			orchestrator._actionSink.WriterFor(StarSystemActorIds.TravelEconomy));
		salaryPayrollAgent.Init(
			StarSystemActorIds.SalaryPayroll,
			orchestrator._actionSink.WriterFor(StarSystemActorIds.SalaryPayroll));
		worldEventScheduleAgent.Init(
			StarSystemActorIds.WorldEvents,
			orchestrator._actionSink.WriterFor(StarSystemActorIds.WorldEvents));

		if (playerAgent is not null)
		{
			playerAgent.Init(
				playerId!,
				engine.CreateSimulation,
				orchestrator._actionSink.WriterFor(playerId!));
			playerAgent.BindImmediateWriter(
				orchestrator._immediateActionSink.WriterFor(playerId!));
			playerAgent.PlanningChanged += orchestrator.OnPlayerPlanningChanged;
		}

		foreach (var (agent, actorId) in trafficAgents)
			agent.Init(actorId, orchestrator._actionSink.WriterFor(actorId));

		orchestrator.ApplySimMode(ESimMode.Running);
		return orchestrator;
	}

	private static void AddPlayerFleet(
		StarMap map,
		string playerFleetUnitId,
		IReadOnlyList<string> shipIds)
	{
		var members = shipIds.Select(id => new FleetMember(id)).ToArray();
		var plan = map.Blueprint.SupplyPlan;
		var hubDock = map.DocksByPoiId[plan.TradeHubPoiId];
		var refineryDock = map.DocksByPoiId[plan.RefineryPoiId];
		var route = map.RoutesById.Values.Single(route =>
			(route.DockAId == hubDock.Id && route.DockBId == refineryDock.Id)
			|| (route.DockBId == hubDock.Id && route.DockAId == refineryDock.Id));
		const int spawnDistance = 20;
		var pathfinder = new GridPathfinder(map.PathfindingTerrain);
		var position = route.Centerline
			.Where(point =>
			{
				var dx = (long)point.X - hubDock.Position.X;
				var dz = (long)point.Z - hubDock.Position.Z;
				return dx * dx + dz * dz >= spawnDistance * spawnDistance
					&& map.PathfindingTerrain.IsTraversable(point);
			})
			.OrderBy(point =>
			{
				var dx = (long)point.X - hubDock.Position.X;
				var dz = (long)point.Z - hubDock.Position.Z;
				return dx * dx + dz * dz;
			})
			.Where(point => pathfinder.FindPath(point, hubDock.Position) is PathfindingResult.Found)
			.Select(point => (Coord?)point)
			.FirstOrDefault()
			?? throw new InvalidOperationException("No reachable player spawn near the trade hub.");
		var spawn = new Spawn(
			playerFleetUnitId,
			EType.PlayerFleet,
			position,
			UnitDefaults.SpeedPerTick(EType.PlayerFleet),
			UnitDefaults.EngageRadius(EType.PlayerFleet),
			UnitDefaults.VisionRadius(EType.PlayerFleet),
			[],
			Factions.EFaction.Player);
		map.FleetRegistry.Add(new Fleet(
			Units.State.FromSpawn(spawn),
			members));
	}

	public void SetRunning() => ApplySimMode(ESimMode.Running);

	public void SetStepped() => ApplySimMode(ESimMode.Stepped);

	public void TogglePause()
	{
		if (_simMode == ESimMode.Running)
			SetStepped();
		else if (_simMode == ESimMode.Stepped)
			SetRunning();
	}

	public void Step()
	{
		if (_simMode != ESimMode.Stepped)
			return;

		AdvanceTick();
	}

	public IReadOnlyList<ITimelineEntry> AdvanceClock()
	{
		CommitPlayerActions();
		var history = _engine.AdvanceTick();
		CommitReactions();
		CommitTravelEconomyActions();
		CommitSalaryPayrollActions();
		CommitWorldEventScheduleActions();
		CommitFleetSpawnerActions();
		CommitContractBoardActions();
		NotifyWorldUpdated();
		return history;
	}

	public void CommitSetup(params IAction<StarMap, ActorRuntime>[] actions)
	{
		if (actions.Length == 0)
			return;

		Commit(actions);
		NotifyWorldUpdated();
	}

	internal void RollbackFailedEngagementLaunch(EngagementCommitted fact, string actorId)
	{
		if (PlayerId is null)
			return;

		new RevertEngagementCommitEffect(fact).Apply(
			Map,
			RuntimeFor(actorId),
			actorId);
		NotifyWorldUpdated();
	}

	public bool ResolveEngagement(string playerId, BattleOutcome outcome)
	{
		var loot = LootCatalog.For(outcome);
		var action = new ResolveEngagementAction(
			playerId,
			outcome,
			loot.Rolls,
			loot.Total);
		if (!ResolveEngagementDef.Instance.IsLegal(action, Map, _engine.ActorRuntimes.For(action)))
			return false;

		Commit(action);
		NotifyWorldUpdated();
		return true;
	}

	public bool TryGrantDebugResources(ResourceBundle resources)
	{
		if (resources.IsEmpty || PlayerId is null || !Map.PlayerResources.CanApply(resources))
			return false;

		var before = Map.PlayerResources.EnumerateBalances()
			.ToDictionary(entry => entry.Id, entry => entry.Balance);
		Commit(new GrantDebugResourcesAction(PlayerId, resources));
		var applied = resources.All(entry =>
			Map.PlayerResources.GetBalance(entry.Key)
			== before.GetValueOrDefault(entry.Key) + entry.Value);
		if (applied)
			NotifyWorldUpdated();

		return applied;
	}

	public bool TryBumpDebugDangerProgression()
	{
		if (PlayerId is null)
			return false;

		Map.BumpDebugDangerProgression();
		NotifyWorldUpdated();
		return true;
	}

	public bool TrySpawnDevBlackMarketLead(out string? failureReason)
	{
		if (PlayerId is null)
		{
			failureReason = "No active player.";
			return false;
		}

		if (!DevBlackMarketLeadSpawner.TrySpawn(Map, null, out _, out failureReason))
			return false;

		NotifyWorldUpdated();
		return true;
	}

	public void RefreshPlayerAgent() => _playerAgent?.OnWorldUpdated();

	public bool TryCommitPlayerInput(IAction action)
	{
		if (_playerAgent is null || PlayerId is null)
		{
			StarMapPresentationDiagnostics.LogInputRejected(action, "no_player_agent");
			return false;
		}

		RefreshPlayerAgent();

		if (!_playerAgent.TryEnqueue([action]))
			return false;

		var advancedClock = !Map.WaitingForPlayerInput;
		if (advancedClock)
			AdvanceClock();

		StarMapPresentationDiagnostics.LogInputCommitted(action, advancedClock);
		return true;
	}

	public IReadOnlyList<ITimelineEntry> AdvanceTick()
	{
		CommitPlayerActions();
		CommitTrafficActions();

		var history = _engine.AdvanceTick();
		CommitReactions();

		CommitTravelEconomyActions();
		CommitSalaryPayrollActions();
		CommitWorldEventScheduleActions();
		CommitFleetSpawnerActions();
		CommitDockedTargetPursuitStops();
		CommitContactActions();
		CommitAutonomousFleetActions();
		CommitContractBoardActions();
		NotifyWorldUpdated();
		return history;
	}

	public void BindSalaryPayrollRoster(Func<IReadOnlyList<SalaryPayrollCandidate>> roster) =>
		_salaryPayrollAgent.BindRoster(roster);

	public void BindFleetSalaryDiscountStacks(Func<int> fleetSalaryDiscountStacks) =>
		_salaryPayrollAgent.BindFleetSalaryDiscountStacks(fleetSalaryDiscountStacks);

	public void AdvanceTicks(int count)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		for (var i = 0; i < count; i++)
			AdvanceTick();
	}

	private void ApplySimMode(ESimMode mode)
	{
		if (_simMode == mode)
			return;

		_simMode = mode;
		ApplyCanWorkPolicy();
	}

	private void ApplyCanWorkPolicy()
	{
		var trafficCanWork = _simMode is ESimMode.Running or ESimMode.Stepped;
		foreach (var (agent, _) in _trafficAgents)
			agent.SetCanWork(trafficCanWork);
		foreach (var (agent, _) in _autonomousAgents)
			agent.SetCanWork(trafficCanWork);

		_contractBoardAgent.SetCanWork(trafficCanWork);
		_fleetSpawnerAgent.SetCanWork(trafficCanWork);
		_travelEconomyAgent.SetCanWork(trafficCanWork && PlayerId is not null);
		_salaryPayrollAgent.SetCanWork(trafficCanWork && PlayerId is not null);
		_worldEventScheduleAgent.SetCanWork(trafficCanWork && PlayerId is not null);
		_playerAgent?.SetCanWork(PlayerId is not null);
	}

	private void OnPlayerPlanningChanged()
	{
		if (_playerAgent?.HasPendingAction != true || _resolvingInputAction)
			return;

		if (PlayerId is null || !Map.WaitingForPlayerInput)
			return;

		if (_playerAgent.PendingActionSkipsStrategicAdvance())
			return;

		_resolvingInputAction = true;
		try
		{
			AdvanceClock();
		}
		finally
		{
			_resolvingInputAction = false;
		}
	}

	private void OnImmediateBatchPublished(string actorId)
	{
		if (PlayerId is null || !string.Equals(actorId, PlayerId, StringComparison.Ordinal))
			throw new InvalidOperationException(
				$"Immediate action lane received unexpected actor '{actorId}'.");

		if (!_immediateActionSink.TryTakeBatch(actorId, out var batch))
			throw new InvalidOperationException(
				$"Immediate action lane did not contain the published batch for '{actorId}'.");

		if (batch.Actions.Count > 0)
			Commit([..batch.Actions]);

		NotifyWorldUpdated();
	}

	private bool CommitPlayerActions()
	{
		if (_playerAgent is null || PlayerId is null)
			return false;

		if (!_playerAgent.Commit())
			return false;

		if (!_actionSink.TryTakeBatch(PlayerId, out var batch) || batch.Actions.Count == 0)
		{
			StarMapPresentationDiagnostics.LogCommitSkipped("empty_batch_after_commit", _playerAgent);
			RefreshPlayerAgent();
			return false;
		}

		Commit([..batch.Actions]);
		return true;
	}

	private void CommitTrafficActions()
	{
		foreach (var (agent, actorId) in _trafficAgents)
		{
			agent.PlanAndPublish();
			if (!_actionSink.TryTakeBatch(actorId, out var batch) || batch.Actions.Count == 0)
				continue;

			Commit([..batch.Actions]);
		}
	}

	private void CommitAutonomousFleetActions()
	{
		EnsureAutonomousAgents();
		foreach (var (agent, actorId) in _autonomousAgents)
		{
			agent.PlanAndPublish();
			if (!_actionSink.TryTakeBatch(actorId, out var batch) || batch.Actions.Count == 0)
				continue;

			Commit([..batch.Actions]);
		}
	}

	private void EnsureAutonomousAgents()
	{
		for (var index = _autonomousAgents.Count - 1; index >= 0; index--)
		{
			var (agent, actorId) = _autonomousAgents[index];
			if (Map.FleetRegistry.TryGet(actorId, out var fleet)
				&& NeedsAutonomousAgent(fleet.State))
				continue;

			agent.SetCanWork(false);
			_autonomousAgents.RemoveAt(index);
		}

		var knownIds = _autonomousAgents
			.Select(entry => entry.ActorId)
			.ToHashSet(StringComparer.Ordinal);
		foreach (var unit in Map.FleetRegistry.All)
		{
			if (!NeedsAutonomousAgent(unit.State) || !knownIds.Add(unit.State.Id))
				continue;

			var agent = new AutonomousFleetExecutionAgent(
				() => _engine.World,
				unitId => _engine.ActorRuntimes.For(unitId),
				_pathfinder);
			agent.Init(unit.State.Id, _actionSink.WriterFor(unit.State.Id));
			agent.SetCanWork(_simMode is ESimMode.Running or ESimMode.Stepped);
			_autonomousAgents.Add((agent, unit.State.Id));
		}
	}

	private static bool NeedsAutonomousAgent(Units.State state) =>
		state.PatrolRadius > 0 || state.PursuitDirective is not null;

	// TODO: this shouldn't sit here, it's a leak
	private void CommitDockedTargetPursuitStops()
	{
		var actions = Map.FleetRegistry.All
			.Select(fleet => fleet.State)
			.Where(state => state.CurrentEngagement is
			{
				Phase: EEngagementPhase.Pursuing,
				Hunting: not null,
			})
			.Where(state =>
				Map.FleetRegistry.TryGet(state.CurrentEngagement!.Hunting!, out var target)
				&& Map.DockAt(target.State) is not null)
			.Select(state => new StopPursuingDockedTargetAction(
				state.Id,
				state.CurrentEngagement!.Hunting!))
			.ToArray();
		if (actions.Length > 0)
			Commit(actions);
	}

	private void CommitContactActions()
	{
		var reached = _contactMonitor.Update(Tick);
		if (reached.Count == 0)
			return;

		var actions = new List<IAction<StarMap, ActorRuntime>>(reached.Count);
		foreach (var contact in reached)
		{
			actions.Add(contact.Target switch
			{
				FleetContactTarget fleet => contact.Intent is { } intent
					? new ReachContactAction(contact.ActorId, fleet.UnitId, intent)
					: throw new InvalidOperationException(
						$"Fleet contact '{fleet.UnitId}' has no contact intent."),
				WreckContactTarget wreck => new ReachWreckageAction(contact.ActorId, wreck.ContractId),
				_ => throw new InvalidOperationException($"Unknown contact target {contact.Target}"),
			});
		}

		Commit([..actions]);
	}

	private void CommitContractBoardActions(bool forceStandardGeneration = false)
	{
		_contractBoardAgent.PlanAndPublish(forceStandardGeneration);
		if (!_actionSink.TryTakeBatch(StarSystemActorIds.Contracts, out var batch) || batch.Actions.Count == 0)
			return;

		Commit([..batch.Actions]);
	}

	private void CommitFleetSpawnerActions()
	{
		_fleetSpawnerAgent.PlanAndPublish();
		if (!_actionSink.TryTakeBatch(StarSystemActorIds.FleetSpawner, out var batch)
			|| batch.Actions.Count == 0)
			return;

		_engine.Commit([..batch.Actions]);
	}

	private void CommitTravelEconomyActions()
	{
		_travelEconomyAgent.PlanAndPublish();
		if (!_actionSink.TryTakeBatch(StarSystemActorIds.TravelEconomy, out var batch)
			|| batch.Actions.Count == 0)
			return;

		_engine.Commit([..batch.Actions]);
	}

	private void CommitSalaryPayrollActions()
	{
		_salaryPayrollAgent.PlanAndPublish();
		if (!_actionSink.TryTakeBatch(StarSystemActorIds.SalaryPayroll, out var batch)
			|| batch.Actions.Count == 0)
			return;

		_engine.Commit([..batch.Actions]);
	}

	private void CommitWorldEventScheduleActions()
	{
		_worldEventScheduleAgent.PlanAndPublish();
		if (!_actionSink.TryTakeBatch(StarSystemActorIds.WorldEvents, out var batch)
			|| batch.Actions.Count == 0)
			return;

		_engine.Commit([..batch.Actions]);
	}

	private void OnContractAccepted(AcceptContractAction accepted)
	{
		foreach (var reaction in StoryObjectiveFulfillment.ReactionsFor(Map, PlayerId, accepted))
		{
			if (!_reactionQueue.Contains(reaction))
				_reactionQueue.Enqueue(reaction);
		}
	}

	private void OnEngagementResolved(ResolveEngagementAction resolved)
	{
		EnqueueContractCompletions(resolved.InitiatorId, EContractKind.Hunt);
		EnqueueContractCompletions(resolved.InitiatorId, EContractKind.Wreckage);
	}

	private void OnFleetMoved(MoveAction move) =>
		PursuitPlanner.NotifyFleetMoved(Map, RuntimeFor, move.UnitId);

	private void OnDeliveryRouteCompleted(Record<DeliveryRouteCompleted> completed)
	{
		if (!Map.ContractRegistry.TryGetState(completed.Value.ContractId, out var state)
			|| string.IsNullOrEmpty(state.HolderUnitId))
			return;

		EnqueueContractCompletions(state.HolderUnitId, EContractKind.Delivery);
	}

	private void OnWreckageInvestigated(InvestigateWreckageAction investigated)
	{
		EnqueueContractCompletions(investigated.ActorId, EContractKind.Wreckage);
	}

	private void EnqueueContractCompletions(string actorId, EContractKind? kind = null)
	{
		foreach (var reaction in ContractReevaluation.ReevaluateFor(
			Map,
			_engine.ActorRuntimes.For(actorId),
			actorId,
			kind))
		{
			if (!_reactionQueue.Contains(reaction))
				_reactionQueue.Enqueue(reaction);
		}
	}

	private IReadOnlyList<ITimelineEntry> Commit(params IAction[] actions)
	{
		var history = _engine.Commit(actions);
		CommitReactions();
		_contractBoardAgent.ReconcilePresentations();
		return history;
	}

	private void CommitReactions()
	{
		while (_reactionQueue.Count > 0)
			_engine.Commit(_reactionQueue.Dequeue());
	}

	private void NotifyWorldUpdated()
	{
		_playerAgent?.OnWorldUpdated();
		WorldUpdated?.Invoke();
	}

	public void Dispose()
	{
		_immediateActionSink.BatchPublished -= OnImmediateBatchPublished;
		_storyObjectiveSubscription.Dispose();
		_engagementResolvedSubscription.Dispose();
		_deliveryTurnInSubscription.Dispose();
		_wreckageInvestigationSubscription.Dispose();
		_resourceTransactionSubscription.Dispose();
		_fleetMoveSubscription.Dispose();
		_engine.Dispose();
	}

}
