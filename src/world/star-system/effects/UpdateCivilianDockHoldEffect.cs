using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Effects;

internal sealed class UpdateCivilianDockHoldEffect(string unitId, CivilianDockHold? hold)
	: IEffect<StarMap, ActorRuntime>
{
	private CivilianDockHold? _previous;

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		var state = world.StateOf(unitId);
		_previous = state.CivilianDockHold;
		state.CivilianDockHold = hold;
		return [];
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId) =>
		world.StateOf(unitId).CivilianDockHold = _previous;
}
