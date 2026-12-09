using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Ids;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class ScheduleLeadSaleTimelineEffect(
	string contractId,
	int acceptedAtTick,
	int deadlineTick) : IEffect<StarMap, ActorRuntime>
{
	private readonly ExpireLeadSaleAction _expiration =
		new(StarSystemActorIds.Contracts, contractId);

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		var failAtTick = deadlineTick + 1;
		world.Timeline.Schedule(
			failAtTick - acceptedAtTick,
			_expiration);
		return [];
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (!world.Timeline.CancelPending(deadlineTick + 1, _expiration))
			throw new InvalidOperationException($"Lead expiration for '{contractId}' was not scheduled.");
	}
}
