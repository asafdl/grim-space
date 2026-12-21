using System.Diagnostics;
using Godot;
using GrimSpace.Battle;
using GrimSpace.Battle.ActivationRound;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Ids;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.World;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Camera;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Abilities;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Log;
using GrimSpace.Math.Grid;
using GrimSpace.Core;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Battle.Presentation.Replay;

public partial class TurnReplayPlayer : Node3D
{
	[Signal]
	public delegate void PlaybackCompleteEventHandler();
	public event Action? PlaybackStarted;
	public event Action<int>? TurnFlowIndexChanged;
	public Action<int, Action>? TurnFlowHandoffRequested { get; set; }

	private static readonly ReplayClipRegistry Clips = ReplayClipRegistry.Default;

	private IReadOnlyDictionary<string, UnitView> _unitViews = new Dictionary<string, UnitView>();
	private Func<string, Color> _colorFor = _ => Colors.White;
	private Action<State, Color> _ensureView = (_, _) => { };
	private Action<string> _removeView = _ => { };
	private Action<IReadOnlyDictionary<string, State>> _synchronizeViews = _ => { };
	private Action<State> _stateChanged = _ => { };
	private Action<GoopSpawnedFacts> _showGoop = _ => { };
	private Action<string> _removeGoop = _ => { };
	private Action<AsteroidBeltChangedFacts, Vector3> _changeAsteroidBelt = (_, _) => { };
	private Action<ImpactFacts, ETeam, IReadOnlyList<string>, Action> _playImpactReaction =
		(_, _, _, completed) => completed();
	private HazardBurstView _hazardBursts = null!;
	private Node3D _dropEffectsRoot = null!;
	private ReplayClipContext _clipContext = null!;
	private IReadOnlyList<ITimelineEntry> _history = [];
	private IReadOnlyDictionary<int, IReadOnlyList<BattleItemDropFact>> _dropsByImpactIndex =
		new Dictionary<int, IReadOnlyList<BattleItemDropFact>>();
	private IReadOnlyList<string> _activationOrder = [];
	private int _flowCompletedCount;
	private int _entryIndex;
	private IAction? _currentAction;
	private long? _firingBeatStarted;
	private double _firingBeatSpeed = 1;
	private double _playbackSpeed = 1;
	private string? _activeActorId;

	private int _turnNumber;
	private Dictionary<string, ETeam> _participants = new(StringComparer.Ordinal);
	private readonly Stopwatch _playbackTimer = new();
	private readonly Stopwatch _phaseTimer = new();
	private EReplayPlaybackPhase _phase;
	private double _playerAnimMs;
	private double _enemyAnimMs;
	private double _systemAnimMs;
	private double _timeToEnemyAnimMs;
	private bool _loggedEnemyAnimStart;
	private double _actionWorkMs;
	private double _spawnWorkMs;
	private double _impactWorkMs;
	private double _scheduledWaitMs;
	private double _actualWaitMs;
	private int _actionCount;
	private int _spawnCount;
	private int _impactCount;

	public bool IsPlaying { get; private set; }
	public bool ItemDropSoundEnabled { get; set; } = true;
	public double PlaybackSpeed
	{
		get => _playbackSpeed;
		set
		{
			ReplayTiming.AtSpeed(1, value);
			_playbackSpeed = value;
		}
	}
	public double CurrentPlaybackSpeed => _clipContext.PlaybackSpeed;

	/// <summary>Per-turn timing diagnostics; off for decorative replays such as the menu backdrop.</summary>
	public bool LogTimings { get; set; } = true;

	private bool _tearingDown;

	public override void _ExitTree()
	{
		_tearingDown = true;
		IsPlaying = false;
		ClearDropEffects();
		base._ExitTree();
	}

	public void Configure(
		IReadOnlyDictionary<string, UnitView> unitViews,
		Func<string, Color> colorFor,
		Action<State, Color> ensureView,
		Action<string> removeView,
		Action<IReadOnlyDictionary<string, State>> synchronizeViews,
		Action<State> stateChanged,
		Action<GoopSpawnedFacts> showGoop,
		Action<string> removeGoop,
		Action<ImpactFacts, ETeam, IReadOnlyList<string>, Action>? playImpactReaction = null,
		Action<AsteroidBeltChangedFacts, Vector3>? changeAsteroidBelt = null)
	{
		_unitViews = unitViews;
		_colorFor = colorFor;
		_ensureView = ensureView;
		_removeView = removeView;
		_synchronizeViews = synchronizeViews;
		_stateChanged = stateChanged;
		_showGoop = showGoop;
		_removeGoop = removeGoop;
		if (playImpactReaction is not null)
			_playImpactReaction = playImpactReaction;
		if (changeAsteroidBelt is not null)
			_changeAsteroidBelt = changeAsteroidBelt;

		_hazardBursts = new HazardBurstView { Name = "HazardBursts" };
		AddChild(_hazardBursts);
		_dropEffectsRoot = new Node3D { Name = "BattleItemDropEffects" };
		AddChild(_dropEffectsRoot);
	}

	public void ResetToLive(
		IReadOnlyDictionary<string, State> turnStart,
		IReadOnlyDictionary<string, State> endStates,
		Action<CameraInterest>? reportInterest = null,
		Action<ImpactShakeScale>? reportImpactShake = null)
	{
		_firingBeatStarted = null;
		ClearDropEffects();
		_dropsByImpactIndex = new Dictionary<int, IReadOnlyList<BattleItemDropFact>>();
		var replayState = new ReplayState(turnStart);
		_clipContext = new ReplayClipContext(
			replayState,
			_unitViews,
			_hazardBursts,
			_colorFor,
			endStates,
			_ensureView,
			DismissUnitPresentation,
			reportInterest,
			reportImpactShake,
			_showGoop,
			_removeGoop);
		foreach (var view in _unitViews.Values)
		{
			if (!IsInstanceValid(view))
				continue;
			view.SetReplayActive(false);
			view.ClearHeatVentFumes();
			view.StopMovementSound();
			view.StopRamAnimation();
			view.StopEngineOvercharge();
			view.ClearMovementTrail();
		}
		_activeActorId = null;
		_hazardBursts.Clear();
		_synchronizeViews(turnStart);
	}

	public void Play(
		TurnReplay replay,
		int turnNumber,
		IReadOnlyDictionary<string, ETeam> participants)
	{
		ClearDropEffects();
		_history = replay.History;
		_dropsByImpactIndex = BattleItemDropReplayLinker.Associate(_history);
		_activationOrder = replay.ActivationOrder;
		_flowCompletedCount = 0;
		_entryIndex = 0;
		_currentAction = null;
		_turnNumber = turnNumber;
		_participants = participants.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
		foreach (var (actorId, view) in _unitViews)
		{
			view.ConfigureMovementTrail(TrailColorFor(actorId), fadeCompletely: true);
			view.SetMovementTrailSimulationEnabled(false);
		}
		_playerAnimMs = 0;
		_enemyAnimMs = 0;
		_systemAnimMs = 0;
		_timeToEnemyAnimMs = 0;
		_loggedEnemyAnimStart = false;
		_actionWorkMs = 0;
		_spawnWorkMs = 0;
		_impactWorkMs = 0;
		_scheduledWaitMs = 0;
		_actualWaitMs = 0;
		_actionCount = 0;
		_spawnCount = 0;
		_impactCount = 0;
		_phase = EReplayPlaybackPhase.Player;
		_playbackTimer.Restart();
		_phaseTimer.Restart();
		IsPlaying = true;
		PlaybackStarted?.Invoke();
		EmitTurnFlowIndexChanged();
		PlayNext();
	}

	private void ContinueAfter(double seconds, Action continuation)
	{
		var waitStart = Stopwatch.GetTimestamp();
		_scheduledWaitMs += seconds * 1000;
		GetTree().CreateTimer(seconds).Timeout += () =>
		{
			if (_tearingDown || !IsInstanceValid(this))
				return;
			_actualWaitMs += Stopwatch.GetElapsedTime(waitStart).TotalMilliseconds;
			continuation();
		};
	}

	private bool WaitForFiringRecovery()
	{
		if (_firingBeatStarted is not { } started)
			return false;

		if (_activeActorId is { } actorId && _unitViews.TryGetValue(actorId, out var view)
			&& view.WaitForShotRecovery(PlayNext))
			return true;

		_firingBeatStarted = null;
		var remaining = ReplayTiming.AtSpeed(
			ReplayTiming.RemainingFiringBeat(Stopwatch.GetElapsedTime(started).TotalSeconds * _firingBeatSpeed),
			_clipContext.PlaybackSpeed);
		if (remaining <= 0)
			return false;
		ContinueAfter(remaining, PlayNext);
		return true;
	}

	private void PlayNext()
	{
		if (_tearingDown || !IsInstanceValid(this))
			return;

		_clipContext.PlaybackSpeed = PlaybackSpeed;
		while (_entryIndex < _history.Count)
		{
			if ((_history[_entryIndex] is IAction or Record<UnitActivationRoundPhase>)
				&& WaitForFiringRecovery())
				return;
			var entry = _history[_entryIndex++];
			var entryStart = Stopwatch.GetTimestamp();
			switch (entry)
			{
				case Record<UnitActivationRoundPhase> { Value: var round }:
					if (round.Phase == EUnitActivationPhase.Start)
						break;
					if (round.UnitId is BattleActorIds.Rules or BattleActorIds.Terrain)
						break;
					_flowCompletedCount++;
					if (_flowCompletedCount < _activationOrder.Count
						&& TurnFlowHandoffRequested is { } handoff)
					{
						handoff(_flowCompletedCount, PlayNext);
						return;
					}
					EmitTurnFlowIndexChanged();
					if (_participants.GetValueOrDefault(round.UnitId) == ETeam.Enemy)
					{
						ContinueAfter(ReplayTiming.AtSpeed(
							ReplayTiming.EnemyActivationHoldSeconds, _clipContext.PlaybackSpeed), PlayNext);
						return;
					}

					break;
				case IAction action:
				{
					_currentAction = action;
					var actorChanged = _activeActorId != action.ActorId;
					if (actorChanged)
					{
						if (_activeActorId is not null && _unitViews.TryGetValue(_activeActorId, out var previous))
							previous.SetReplayActive(false);
						_activeActorId = action.ActorId;
						if (_unitViews.TryGetValue(action.ActorId, out var active))
							active.SetReplayActive(
								true,
								team: _participants[action.ActorId]);
					}
					BeginPhase(ReplayActorPhase.Classify(action.ActorId, _participants));
					ReportActionInterest(action);
					_clipContext.FollowingActions = ReplayClipContext.FollowingMovementActions(
						_history.Skip(_entryIndex), action.ActorId);
					_clipContext.FollowingRecords = _history
						.Skip(_entryIndex)
						.TakeWhile(entry => entry is IRecord)
						.Cast<IRecord>()
						.ToArray();
					if (ReplayClipContext.IsFiringAction(action))
					{
						_firingBeatStarted = Stopwatch.GetTimestamp();
						_firingBeatSpeed = _clipContext.PlaybackSpeed;
					}
					Clips.TryPlay(action, _clipContext, out var playback);
					if (playback.Pauses && ReplayClipContext.ShotRecoilMount(action) is { } mount)
						_unitViews[action.ActorId].AnimateShotRecoil(
							mount, TrailColorFor(action.ActorId),
							_clipContext.Pace / _clipContext.PlaybackSpeed);
					if (action is not (HeadingTurnAction or RollAction)
						&& !ReplayClipContext.PlaysDuringMovement(action))
						_clipContext.PreviousMovementBeat = action;
					_actionWorkMs += Stopwatch.GetElapsedTime(entryStart).TotalMilliseconds;
					_actionCount++;
					if (playback.Pauses)
					{
						ContinueAfter(playback.PauseSeconds, PlayNext);
						return;
					}

					break;
				}
				case Record<ReinforcementWaveArrived> { Value: var wave }:
					BeginPhase(EReplayPlaybackPhase.Enemy);
					var arrivals = CreateTween();
					ReinforcementArrivalPlayback.Queue(arrivals, wave.ShipIds, MaterializeReinforcement, PlaybackSpeed);
					arrivals.Finished += PlayNext;
					return;
				case Record<SpawnFacts> { Value: var spawn }:
					BeginPhase(ReplayActorPhase.Classify(spawn.SourceId, _participants));
					ApplySpawn(spawn);
					_spawnWorkMs += Stopwatch.GetElapsedTime(entryStart).TotalMilliseconds;
					_spawnCount++;
					break;
				case Record<GoopSpawnedFacts> { Value: var goopSpawned }:
					BeginPhase(ReplayActorPhase.Classify(goopSpawned.SourceId, _participants));
					_showGoop(goopSpawned);
					break;
				case Record<GoopDissipatedFacts> { Value: var goopDissipated }:
					BeginPhase(ReplayActorPhase.Classify(goopDissipated.SourceId, _participants));
					_removeGoop(goopDissipated.HazardId);
					break;
				case Record<ImpactFacts> { Value: var impact }:
					BeginPhase(ReplayActorPhase.Classify(impact.SourceId, _participants));
					_impactCount++;
					if (PlayImpact(impact, _entryIndex - 1))
					{
						_impactWorkMs += Stopwatch.GetElapsedTime(entryStart).TotalMilliseconds;
						return;
					}
					_impactWorkMs += Stopwatch.GetElapsedTime(entryStart).TotalMilliseconds;
					break;
				case Record<AsteroidBeltChangedFacts> { Value: var belt }:
					_changeAsteroidBelt(
						belt,
						_unitViews.TryGetValue(belt.SourceId, out var sourceView) && IsInstanceValid(sourceView)
							? sourceView.GlobalPosition
							: WorldMapping.ToWorld(belt.Cell));
					break;
				case Record<HealFacts> { Value: var heal }:
					BeginPhase(ReplayActorPhase.Classify(heal.SourceId, _participants));
					if (PlayHeal(heal))
						return;
					break;
				case Record<HeatChangedFacts> { Value: var heat }:
					ApplyHeatChanged(heat);
					break;
				case Record<CryoPlumeCooledFacts> { Value: var cooled }:
					if (_unitViews.TryGetValue(cooled.ActorId, out var cooledView) && IsInstanceValid(cooledView))
						cooledView.PlayHeatVentFumes();
					break;
				case Record<ThirstForScrapChangedFacts> { Value: var changed }:
					_clipContext.ReplayState.ApplyThirstForScrap(changed);
					break;
				case Record<ReactiveShieldsChangedFacts> { Value: var changed }:
					_clipContext.ReplayState.ApplyReactiveShields(changed);
					break;
				case Record<ShieldsChangedFacts> { Value: var shields }:
					if (PlayShieldChange(shields))
						return;
					break;
				case Record<ProtectionDroneChangedFacts> { Value: var drone }:
					if (PlayProtectionDrone(drone))
						return;
					break;
			}
		}

		if (!WaitForFiringRecovery())
			Finish();
	}

	private void EmitTurnFlowIndexChanged()
	{
		var current = _activationOrder.Count == 0
			? 0
			: System.Math.Min(_flowCompletedCount, _activationOrder.Count - 1);
		TurnFlowIndexChanged?.Invoke(current);
	}

	private void MaterializeReinforcement(string id, double speed)
	{
		var state = _clipContext.EndStates[id];
		_clipContext.ReplayState.Add(state);
		_ensureView(state, _colorFor(id));
		var view = _unitViews[id];
		view.ConfigureMovementTrail(TrailColorFor(id), fadeCompletely: true);
		view.SetMovementTrailSimulationEnabled(false);
		view.AnimateTeleportArrival(state, speed);
	}

	private void ApplySpawn(SpawnFacts spawn)
	{
		if (_participants.TryGetValue(spawn.SourceId, out var team))
			_participants[spawn.TargetId] = team;

		switch (spawn.EntityType)
		{
			case EType.VoidBomb:
				ApplyVoidBombSpawn(spawn);
				break;
			case EType.RepurposedMiner:
				ApplyRepurposedMinerSpawn(spawn);
				break;
		}
	}

	private void ApplyVoidBombSpawn(SpawnFacts spawn)
	{
		var spawned = spawn.SpawnedState.Clone();
		_clipContext.ReplayState.Add(spawned);
		_clipContext.EnsureView(spawned, _clipContext.ColorFor(spawned.Id));
		var view = _clipContext.UnitViews[spawned.Id];
		view.ConfigureMovementTrail(TrailColorFor(spawned.Id), fadeCompletely: true);
		view.Sync(spawned);
		_clipContext.PendingVoidBombMountedOn = null;
	}

	private void ApplyRepurposedMinerSpawn(SpawnFacts spawn)
	{
		var spawned = spawn.SpawnedState.Clone();
		_clipContext.ReplayState.Add(spawned);
		_clipContext.EnsureView(spawned, _clipContext.ColorFor(spawned.Id));
		var view = _clipContext.UnitViews[spawned.Id];
		view.ConfigureMovementTrail(TrailColorFor(spawned.Id), fadeCompletely: true);
		view.Sync(spawned);
	}

	private void ApplyHeatChanged(HeatChangedFacts heat)
	{
		_clipContext.ReplayState.ApplyHeat(heat);
		if (!_clipContext.UnitViews.TryGetValue(heat.ActorId, out var view) || !IsInstanceValid(view))
			return;

		view.RefreshHeat(_clipContext.ReplayState.StateOf(heat.ActorId));
	}

	private bool PlayHeal(HealFacts heal)
	{
		_clipContext.ReplayState.ApplyHeal(heal);
		if (!_clipContext.ReplayState.Contains(heal.TargetId))
			return false;

		var state = _clipContext.ReplayState.StateOf(heal.TargetId);
		_stateChanged(state);
		if (!_clipContext.UnitViews.TryGetValue(heal.TargetId, out var view))
			return false;

		view.AnimateShields(state, _clipContext.PlaybackSpeed);
		view.PlayHealPopup(heal.ShieldRestored, heal.HullRestored, _clipContext.PlaybackSpeed);
		_clipContext.ReportInterest?.Invoke(new CameraInterest(
			UnitInterestPoints(_clipContext.ReplayState, heal.SourceId, heal.TargetId),
			CameraImportance.Combat));

		ContinueAfter(_clipContext.Seconds(ReplayTiming.ImpactPauseSeconds), PlayNext);
		return true;
	}

	private bool PlayProtectionDrone(ProtectionDroneChangedFacts drone)
	{
		_clipContext.ReplayState.ApplyProtectionDrone(drone);
		if (!_clipContext.ReplayState.Contains(drone.TargetId))
			return false;

		var state = _clipContext.ReplayState.StateOf(drone.TargetId);
		_stateChanged(state);
		if (!_clipContext.UnitViews.TryGetValue(drone.TargetId, out var view))
			return false;

		Vector3? origin = drone.Status is not null
			&& _clipContext.UnitViews.TryGetValue(drone.SourceId, out var source)
				? source.GlobalPosition + Vector3.Up * 0.4f
				: null;
		var duration = view.AnimateProtectionDrone(state, origin, _clipContext.PlaybackSpeed);
		if (duration <= 0)
			return false;
		_clipContext.ReportInterest?.Invoke(new CameraInterest(
			UnitInterestPoints(_clipContext.ReplayState, drone.SourceId, drone.TargetId),
			CameraImportance.Combat));
		ContinueAfter(duration, PlayNext);
		return true;
	}

	private bool PlayShieldChange(ShieldsChangedFacts shields)
	{
		_clipContext.ReplayState.ApplyShields(shields);
		if (!_clipContext.ReplayState.Contains(shields.TargetId))
			return false;

		var state = _clipContext.ReplayState.StateOf(shields.TargetId);
		_stateChanged(state);
		if (!_clipContext.UnitViews.TryGetValue(shields.TargetId, out var view))
			return false;

		var duration = view.AnimateShields(state, _clipContext.PlaybackSpeed);
		if (duration <= 0 || IsOwnManeuver(shields.TargetId))
			return false;
		_clipContext.ReportInterest?.Invoke(new CameraInterest(
			UnitInterestPoints(_clipContext.ReplayState, shields.TargetId, shields.TargetId),
			CameraImportance.Combat));
		ContinueAfter(duration, PlayNext);
		return true;
	}

	// Per-AP shield passives (Shield Dynamo) fire on every maneuver step; animate them without stalling the move.
	private bool IsOwnManeuver(string actorId) =>
		_currentAction is MoveStepAction or HeadingTurnAction or RollAction
		&& _currentAction.ActorId == actorId;

	private bool PlayImpact(ImpactFacts impact, int entryIndex)
	{
		if (impact.IsLethal)
			ShowDropEffects(entryIndex);

		ReportImpactInterest(impact);
		_clipContext.ReplayState.ApplyImpact(impact);
		if (!_clipContext.ReplayState.Contains(impact.TargetId))
			return false;

		var state = _clipContext.ReplayState.StateOf(impact.TargetId);
		if (impact.TotalDamage > 0 && impact.Cause != EImpactCause.VoidBombBlast)
		{
			_clipContext.ReportImpactShake?.Invoke(new ImpactShakeScale(
				impact.TotalDamage,
				impact.HullDamage,
				!state.IsAlive,
				ImpactRecoil.WorldDirectionFromHit(state, impact.Face)));
		}
		_stateChanged(state);
		if (!_clipContext.UnitViews.TryGetValue(impact.TargetId, out var view))
			return false;

		if (impact.Cause == EImpactCause.VoidBombBlast && impact.TargetId == impact.SourceId)
		{
			DismissUnitPresentation(impact.TargetId);
			_removeView(impact.TargetId);
			return false;
		}

		if (!state.IsAlive)
			ClearReplayMovementTrail(impact.TargetId);

		if (state.IsAlive)
			view.AnimateShields(state, _clipContext.PlaybackSpeed);
		else
			view.ShowPendingDeath(state);
		view.PlayImpactSparks(
			impact.ShieldDamage,
			impact.HullDamage,
			lightning: impact.Cause == EImpactCause.LightningCannonBurst,
			impact.Face,
			_clipContext.PlaybackSpeed);
		view.PlayDamagePopup(impact.ShieldDamage, impact.HullDamage, _clipContext.PlaybackSpeed);

		var died = !state.IsAlive;
		if (died)
			view.PlayDeathExplosion(_clipContext.PlaybackSpeed);

		var firingElapsed = _firingBeatStarted is { } started
			? Stopwatch.GetElapsedTime(started).TotalSeconds * _firingBeatSpeed
			: 0;
		var pause = ReplayTiming.AtSpeed(
			ReplayTiming.ImpactPause(impact, _currentAction, firingElapsed, _clipContext.Pace),
			_clipContext.PlaybackSpeed);

		ContinueAfter(pause, () =>
		{
			var cleanupStart = Stopwatch.GetTimestamp();
			if (died)
			{
				_removeView(impact.TargetId);
			}
			else if (_clipContext.UnitViews.TryGetValue(impact.TargetId, out var lingering)
				&& IsInstanceValid(lingering)
				&& _clipContext.ReplayState.Contains(impact.TargetId))
			{
				lingering.Sync(_clipContext.ReplayState.StateOf(impact.TargetId));
			}

			_impactWorkMs += Stopwatch.GetElapsedTime(cleanupStart).TotalMilliseconds;
			var livingAllies = _participants
				.Where(pair => pair.Value == ETeam.Player
					&& _clipContext.ReplayState.Contains(pair.Key)
					&& _clipContext.ReplayState.StateOf(pair.Key).IsAlive)
				.Select(pair => pair.Key).ToArray();
			_playImpactReaction(impact, _participants.GetValueOrDefault(impact.TargetId, ETeam.Enemy),
				livingAllies, PlayNext);
		});
		return true;
	}

	private void ShowDropEffects(int impactEntryIndex)
	{
		if (!_dropsByImpactIndex.TryGetValue(impactEntryIndex, out var drops))
			return;

		var camera = GetViewport().GetCamera3D()
			?? throw new InvalidOperationException("Battle replay requires an active camera for item drop effects.");
		foreach (var drop in drops)
		{
			var effect = new CoreDropEffect
			{
				Name = $"ItemDrop_{drop.TargetId}",
				TopLevel = true,
			};
			_dropEffectsRoot.AddChild(effect);
			effect.GlobalPosition = WorldMapping.ToWorld(drop.DeathPosition);
			effect.Play(
				drop.Item,
				camera,
				startDelaySeconds: CoreDropEffect.BattleStartDelaySeconds,
				pace: _clipContext.Pace / _clipContext.PlaybackSpeed,
				playSound: ItemDropSoundEnabled);
		}
	}

	private void ClearDropEffects()
	{
		if (_dropEffectsRoot is null || !IsInstanceValid(_dropEffectsRoot))
			return;

		foreach (var effect in _dropEffectsRoot.GetChildren().OfType<CoreDropEffect>())
			if (IsInstanceValid(effect))
				effect.Cancel();
	}

	private void DismissUnitPresentation(string unitId)
	{
		ClearReplayMovementTrail(unitId);
		if (_unitViews.TryGetValue(unitId, out var view))
			view.HideVisual();
	}

	private void ClearReplayMovementTrail(string unitId)
	{
		if (_unitViews.TryGetValue(unitId, out var view))
			view.ClearMovementTrail();
	}

	private Color TrailColorFor(string actorId) =>
		_participants.GetValueOrDefault(actorId) switch
		{
			ETeam.Player => new Color(0.18f, 0.62f, 1f),
			ETeam.Enemy => new Color(1f, 0.2f, 0.16f),
			_ => new Color(0.72f, 0.78f, 0.86f),
		};

	private void BeginPhase(EReplayPlaybackPhase phase)
	{
		if (phase == _phase)
			return;

		FlushPhase();
		_phase = phase;
		_phaseTimer.Restart();

		if (phase == EReplayPlaybackPhase.Enemy && !_loggedEnemyAnimStart)
		{
			_timeToEnemyAnimMs = _playbackTimer.Elapsed.TotalMilliseconds;
			_loggedEnemyAnimStart = true;
		}

		_clipContext.Pace = phase == EReplayPlaybackPhase.Enemy ? ReplayTiming.EnemyPace : 1;
	}

	private void FlushPhase()
	{
		var elapsed = _phaseTimer.Elapsed.TotalMilliseconds;
		switch (_phase)
		{
			case EReplayPlaybackPhase.Player:
				_playerAnimMs += elapsed;
				break;
			case EReplayPlaybackPhase.Enemy:
				_enemyAnimMs += elapsed;
				break;
			case EReplayPlaybackPhase.System:
				_systemAnimMs += elapsed;
				break;
		}
	}

	private void ReportActionInterest(IAction action)
	{
		if (_clipContext.ReportInterest is null)
			return;

		if (action is VoidBombAction torpedo)
		{
			var firer = _clipContext.ReplayState.StateOf(torpedo.ActorId);
			var (launchCell, _, _) = VoidBombMount.LaunchPose(firer, torpedo.MountedOn);
			_clipContext.ReportInterest(new CameraInterest(
				[
					WorldMapping.ToWorld(firer.Position),
					WorldMapping.ToWorld(launchCell),
				],
				CameraImportance.Combat));
			return;
		}

		if (action is SpawnRepurposedMinerAction deploy)
		{
			var carrier = _clipContext.ReplayState.StateOf(deploy.ActorId);
			var (launchCell, _, _) = MinerBayMount.LaunchPose(carrier, deploy.MountedOn);
			_clipContext.ReportInterest(new CameraInterest(
				[
					WorldMapping.ToWorld(carrier.Position),
					WorldMapping.ToWorld(launchCell),
				],
				CameraImportance.Combat));
		}
	}

	private void ReportImpactInterest(ImpactFacts impact)
	{
		if (_clipContext.ReportInterest is null)
			return;

		var points = UnitInterestPoints(_clipContext.ReplayState, impact.SourceId, impact.TargetId);
		_clipContext.ReportInterest(new CameraInterest(points, CameraImportance.Combat));
	}

	internal static IReadOnlyList<Vector3> UnitInterestPoints(
		ReplayState replayState,
		string sourceId,
		string targetId)
	{
		var target = replayState.StateOf(targetId).Position;
		var points = new List<Vector3>(2);
		if (replayState.Contains(sourceId))
		{
			var source = replayState.StateOf(sourceId).Position;
			points.Add(WorldMapping.ToWorld(source));
		}

		points.Add(WorldMapping.ToWorld(target));
		return points;
	}

	private void Finish()
	{
		if (_activeActorId is not null && _unitViews.TryGetValue(_activeActorId, out var active))
			active.SetReplayActive(false);
		_activeActorId = null;
		FlushPhase();
		IsPlaying = false;
		EmitTurnFlowIndexChanged();

		if (LogTimings)
			LogTimingBreakdown();
		EmitSignal(SignalName.PlaybackComplete);
	}

	private void LogTimingBreakdown()
	{
		var totalMs = _playbackTimer.Elapsed.TotalMilliseconds;
		GameLog.Log(
			$"Turn {_turnNumber} replay: total={totalMs:F1}ms "
			+ $"playerAnim={_playerAnimMs:F1}ms "
			+ $"enemyAnim={_enemyAnimMs:F1}ms "
			+ $"systemAnim={_systemAnimMs:F1}ms "
			+ $"toEnemyAnim={_timeToEnemyAnimMs:F1}ms "
			+ $"history={_history.Count}");
		GameLog.Log(
			$"Turn {_turnNumber} replay breakdown: "
			+ $"actions={_actionCount}/{_actionWorkMs:F1}ms "
			+ $"spawns={_spawnCount}/{_spawnWorkMs:F1}ms "
			+ $"impacts={_impactCount}/{_impactWorkMs:F1}ms "
			+ $"waitScheduled={_scheduledWaitMs:F1}ms "
			+ $"waitActual={_actualWaitMs:F1}ms "
			+ $"other={totalMs - _actionWorkMs - _spawnWorkMs - _impactWorkMs - _actualWaitMs:F1}ms");
	}
}
