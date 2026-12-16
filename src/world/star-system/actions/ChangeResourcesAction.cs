using GrimSpace.Core.Actions;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record ChangeResourcesAction(
	string ActorId,
	string Source,
	ResourceBundle Resources) : IAction<StarMap, ActorRuntime>
{
	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		ChangeResourcesActionDef.Instance;
}

public sealed class ChangeResourcesActionDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	public static ChangeResourcesActionDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];

	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime) =>
		action is ChangeResourcesAction change
		&& !string.IsNullOrWhiteSpace(change.Source)
		&& !change.Resources.IsEmpty
		&& world.PlayerResources.CanApply(change.Resources);

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(
		IAction action,
		StarMap world,
		ActorRuntime runtime)
	{
		var change = (ChangeResourcesAction)action;
		return [new ChangeResourceEffect(change.Source, change.Resources)];
	}
}
