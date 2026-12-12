using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Effects;

internal sealed class UpdateRoutePatrolEffect(string unitId, RoutePatrolProgress progress)
	: IEffect<StarMap, ActorRuntime>
{
	private RoutePatrolProgress? _previous;

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		var state = world.StateOf(unitId);
		_previous = state.RoutePatrol;
		state.RoutePatrol = progress;
		return [];
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId) =>
		world.StateOf(unitId).RoutePatrol = _previous;
}
