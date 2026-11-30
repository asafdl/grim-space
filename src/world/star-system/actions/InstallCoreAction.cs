using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record InstallCoreAction(
	string ActorId, string CoreId, string ShipId, CoreSlot Slot, string? ExpectedCoreId = null)
	: IAction<StarMap, ActorRuntime>
{
	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		InstallCoreActionDef.Instance;
}

public sealed class InstallCoreActionDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	public static InstallCoreActionDef Instance { get; } = new();
	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];
	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime) =>
		action is InstallCoreAction install
		&& install.ActorId == GrimSpace.Run.State.PlayerFleetUnitId
		&& !string.IsNullOrEmpty(install.CoreId) && !string.IsNullOrEmpty(install.ShipId)
		&& world.FleetRegistry.TryGet(install.ActorId, out var fleet)
		&& fleet.State.CurrentEngagement?.Phase != EEngagementPhase.Engaged
		&& world.ItemInventory is { } inventory
		&& inventory.IsOwnedBy(install.CoreId, install.ActorId)
		&& inventory.CanInstallCore(install.CoreId, install.ShipId, install.Slot, install.ExpectedCoreId);

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(IAction action, StarMap world, ActorRuntime runtime)
	{
		if (action is not InstallCoreAction install || !IsLegal(action, world, runtime))
			throw new InvalidOperationException("Core installation is no longer legal.");
		return [new InstallCoreEffect(install.CoreId, install.ShipId, install.Slot, install.ExpectedCoreId)];
	}
}
