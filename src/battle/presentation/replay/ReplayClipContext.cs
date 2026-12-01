using Godot;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation.Camera;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Abilities;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using BattleOrientation = GrimSpace.Battle.Movement.Orientation;

namespace GrimSpace.Battle.Presentation.Replay;

public sealed class ReplayClipContext(
	ReplayState replayState,
	IReadOnlyDictionary<string, UnitView> unitViews,
	HazardBurstView hazardBursts,
	Func<string, Color> colorFor,
	IReadOnlyDictionary<string, State> endStates,
	Action<State, Color> ensureView,
	Action<string> dismissUnitPresentation,
	Action<CameraInterest>? reportInterest = null,
	Action<ImpactShakeScale>? reportImpactShake = null,
	Action<GoopSpawnedFacts>? showGoop = null,
	Action<string>? removeGoop = null)
{
	public ReplayState ReplayState { get; } = replayState;
	public IReadOnlyDictionary<string, UnitView> UnitViews { get; } = unitViews;
	public HazardBurstView HazardBursts { get; } = hazardBursts;
	public Func<string, Color> ColorFor { get; } = colorFor;
	public IReadOnlyDictionary<string, State> EndStates { get; } = endStates;
	public Action<State, Color> EnsureView { get; } = ensureView;

	/// <summary>
	/// Replay-only: hide hull and movement trail before <see cref="ReplayState"/>
	/// reflects death (e.g. void bomb detonate VFX lead-in). Live world is unchanged until playback ends.
	/// </summary>
	public Action<string> DismissUnitPresentation { get; } = dismissUnitPresentation;

	public Action<CameraInterest>? ReportInterest { get; } = reportInterest;
	public Action<ImpactShakeScale>? ReportImpactShake { get; } = reportImpactShake;
	public Action<GoopSpawnedFacts>? ShowGoop { get; } = showGoop;
	public Action<string>? RemoveGoop { get; } = removeGoop;
	public ESpatialOrientation? PendingVoidBombMountedOn { get; set; }
	public double Pace { get; set; } = 1;
	public double PlaybackSpeed { get; set; } = 1;

	public double Seconds(double seconds) => ReplayTiming.AtSpeed(seconds * Pace, PlaybackSpeed);

	public IReadOnlyList<IAction> FollowingActions { internal get; set; } = [];
	public IReadOnlyList<IRecord> FollowingRecords { get; set; } = [];
	internal IAction? PreviousMovementBeat { get; set; }

	internal static bool IsFiringAction(IAction action) =>
		action is StingAction or HighVelocityRodAction or GoopGunAction
			or LightningCannonAction or ScrapDroneSwarmAction or VoidBombAction;

	internal static ESpatialOrientation? ShotRecoilMount(IAction action) => action switch
	{
		StingAction sting => sting.MountedOn,
		HighVelocityRodAction rod => rod.MountedOn,
		LightningCannonAction lightning => lightning.MountedOn,
		_ => null,
	};

	internal (double Seconds, Tween.EaseType? Ease) MovementTiming(string actorId)
	{
		var following = FollowingActions
			.SkipWhile(action => action.ActorId == actorId
				&& (action is HeadingTurnAction or RollAction || PlaysDuringMovement(action)))
			.FirstOrDefault();
		var braking = following is not null && following.ActorId == actorId && IsFiringAction(following);
		var accelerating = PreviousMovementBeat is { } previous
			&& previous.ActorId == actorId && IsFiringAction(previous);
		var seconds = Seconds(ReplayTiming.CruiseMoveStepSeconds);
		if (!braking && !accelerating)
			return (seconds, null);

		return (seconds * 2, braking && accelerating ? Tween.EaseType.InOut
			: braking ? Tween.EaseType.Out : Tween.EaseType.In);
	}

	internal static IReadOnlyList<IAction> FollowingMovementActions(
		IEnumerable<ITimelineEntry> entries, string actorId)
	{
		var actions = new List<IAction>();
		foreach (var entry in entries)
		{
			switch (entry)
			{
				case IAction action:
					if (action.ActorId != actorId)
						return actions;
					actions.Add(action);
					break;
				case Record<MovedFacts> { Value.ActorId: var movedActor } when movedActor == actorId:
				case Record<HeatChangedFacts> { Value.ActorId: var heatedActor } when heatedActor == actorId:
				case Record<ShieldsChangedFacts> { Value.TargetId: var shieldedActor } when shieldedActor == actorId:
					break;
				default:
					return actions;
			}
		}

		return actions;
	}

	public AreaDamageFacts? FollowingAreaDamage(string sourceId, EImpactCause cause)
	{
		foreach (var record in FollowingRecords.OfType<Record<AreaDamageFacts>>())
		{
			if (record.Value.SourceId == sourceId && record.Value.Cause == cause)
				return record.Value;
		}

		return null;
	}

	public MovedFacts? FollowingMoved(string actorId)
	{
		foreach (var record in FollowingRecords.OfType<Record<MovedFacts>>())
		{
			if (record.Value.ActorId == actorId)
				return record.Value;
		}

		return null;
	}

	public bool OrientationFlowsIntoMove(string actorId)
	{
		foreach (var action in FollowingActions)
		{
			if (action.ActorId != actorId)
				return false;
			if (action is HeadingTurnAction or RollAction)
				continue;
			return action is MoveStepAction;
		}

		return false;
	}

	internal static Coord? ReversalPeak(
		State state, MoveStepAction move, IReadOnlyList<IAction> followingActions)
	{
		if (move.Direction != ESpatialOrientation.Forward || followingActions.Count < 3
			|| followingActions[0] is not MoveStepAction first
			|| followingActions[1] is not MoveStepAction second
			|| followingActions[2] is not MoveStepAction third
			|| first.ActorId != move.ActorId || second.ActorId != move.ActorId || third.ActorId != move.ActorId
			|| third.Direction != ESpatialOrientation.Forward
			|| !((first.Direction == ESpatialOrientation.Dorsal && second.Direction == ESpatialOrientation.Ventral)
				|| (first.Direction == ESpatialOrientation.Ventral && second.Direction == ESpatialOrientation.Dorsal)))
			return null;

		return state.Position + BodyFrame.From(state).Step(first.Direction);
	}

	/// <summary>Self-cast abilities whose replay effect rides on the ship, so movement flows through them.</summary>
	internal static bool PlaysDuringMovement(IAction action) =>
		action is HeatVentsAction or OverchargeEnginesAction;

	/// <summary>True when the actor's next replayed action is a move, after any in-flight self casts.</summary>
	internal bool ContinuesMoving(string actorId) =>
		FollowingActions.SkipWhile(PlaysDuringMovement).FirstOrDefault()
			is MoveStepAction or VoidBombMoveStepAction;

	/// <summary>Projected actor pose after its next move, when that move continues this one.</summary>
	public State? NextMoveState(string actorId)
	{
		var projected = ReplayState.StateOf(actorId).Clone();
		foreach (var action in FollowingActions)
		{
			if (action.ActorId != actorId)
				return null;

			switch (action)
			{
				case HeadingTurnAction heading:
					BattleOrientation.ApplyHeadingTurn(projected, heading.Turn);
					break;
				case RollAction roll:
					BattleOrientation.ApplyRoll(projected, roll.Direction);
					break;
				case MoveStepAction move:
					projected.Position += BodyFrame.From(projected).Step(move.Direction);
					return projected;
				case VoidBombMoveStepAction move:
					projected.Position += BodyFrame.From(projected).Step(move.Direction);
					return projected;
				case var cast when PlaysDuringMovement(cast):
					break;
				default:
					return null;
			}
		}

		return null;
	}
}
