using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record ShelterAtDockAction(string ActorId, bool ThreatVisible) : IAction<StarMap, ActorRuntime>
{
	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		ShelterAtDockDef.Instance;
}

public sealed class ShelterAtDockDef : IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	private const int RequiredClearTicks = 40;

	public static ShelterAtDockDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];

	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime) =>
		action is ShelterAtDockAction wait
		&& world.FleetRegistry.TryGet(wait.ActorId, out var fleet)
		&& fleet.State.CanShelterFromPirates
		&& world.DockAt(fleet.State) is not null
		&& (wait.ThreatVisible
			? fleet.State.CivilianDockHold is not { ClearSinceTick: null }
			: fleet.State.CivilianDockHold is { } hold
				&& (hold.ClearSinceTick is not { } since || world.Timeline.Clock.Current - since >= RequiredClearTicks));

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(IAction action, StarMap world, ActorRuntime runtime)
	{
		var wait = (ShelterAtDockAction)action;
		var hold = wait.ThreatVisible
			? new CivilianDockHold()
			: world.StateOf(wait.ActorId).CivilianDockHold?.ClearSinceTick is null
				? new CivilianDockHold(world.Timeline.Clock.Current)
				: null;
		return [new UpdateCivilianDockHoldEffect(wait.ActorId, hold)];
	}
}
