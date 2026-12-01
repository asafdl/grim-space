using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Battle.Presentation.Replay.Clips;

public sealed class StingActionClip : IReplayClip
{
	public Type ActionType => typeof(StingAction);

	public ClipPlayback Play(IAction action, ReplayClipContext context)
	{
		var sting = (StingAction)action;
		var state = context.ReplayState.StateOf(sting.ActorId);
		state.MountRuntimeFor(new AbilityMount(EAbilityKind.Sting, sting.MountedOn)).UsesRemaining--;
		var area = context.FollowingAreaDamage(sting.ActorId, EImpactCause.Sting)
			?? throw new InvalidOperationException("Sting replay is missing resolved area facts.");
		if (area.Cells.Count == 0)
			return ClipPlayback.Instant;
		var end = area.Cells.MaxBy(cell => state.Position.ManhattanDistanceTo(cell));
		var direction = end - state.Position;
		var up = Coord.Dot(direction, state.Dorsal) != 0 ? state.Fore : state.Dorsal;
		context.HazardBursts.PlayStingShot(state.Position, end, up, context.PlaybackSpeed);
		return ClipPlayback.Pause(ReplayTiming.AtSpeed(StingShotEffect.ImpactSeconds, context.PlaybackSpeed));
	}
}
