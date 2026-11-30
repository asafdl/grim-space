using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record ScrapCoresAction : IAction<StarMap, ActorRuntime>
{
	public string ActorId { get; }
	public IReadOnlyList<string> CoreIds { get; }
	public string? BattleId { get; }
	public ScrapCoresAction(string actorId, IReadOnlyList<string> coreIds, string? battleId = null)
	{
		ArgumentNullException.ThrowIfNull(coreIds);
		ActorId = actorId;
		CoreIds = Array.AsReadOnly(coreIds.ToArray());
		BattleId = battleId;
	}
	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		ScrapCoresActionDef.Instance;
}

public sealed class ScrapCoresActionDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	public static ScrapCoresActionDef Instance { get; } = new();
	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];
	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;
	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime)
	{
		if (action is not ScrapCoresAction scrap || scrap.ActorId != GrimSpace.Run.State.PlayerFleetUnitId
			|| scrap.CoreIds.Count == 0 || scrap.CoreIds.Any(string.IsNullOrEmpty)
			|| scrap.CoreIds.Distinct(StringComparer.Ordinal).Count() != scrap.CoreIds.Count
			|| scrap.BattleId is not null && string.IsNullOrWhiteSpace(scrap.BattleId)
			|| !world.FleetRegistry.TryGet(scrap.ActorId, out var fleet)
			|| fleet.State.CurrentEngagement?.Phase == EEngagementPhase.Engaged
			|| world.ItemInventory is not { } inventory)
			return false;
		var stash = inventory.StashCoresOwnedBy(scrap.ActorId).ToDictionary(core => core.Id);
		if (!scrap.CoreIds.All(stash.ContainsKey))
			return false;
		return world.PlayerResources.CanApply(Inventory.ScrapYieldFor(scrap.CoreIds.Select(id => stash[id])));
	}
	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(IAction action, StarMap world, ActorRuntime runtime)
	{
		if (action is not ScrapCoresAction scrap || !IsLegal(action, world, runtime))
			throw new InvalidOperationException("Selected cores can no longer be scrapped.");
		var cores = scrap.CoreIds.Select(id => (CoreItem)world.ItemInventory!.GetItem(id)).ToArray();
		return
		[
			new ScrapCoresEffect(cores, scrap.BattleId),
			new ChangeResourceEffect(TransactionSource.CoreScrap,
				Inventory.ScrapYieldFor(cores)),
		];
	}
}
