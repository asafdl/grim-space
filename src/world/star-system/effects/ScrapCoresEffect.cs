using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Runtime;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class ScrapCoresEffect(IReadOnlyList<CoreItem> cores, string? battleId = null) : IEffect<StarMap, ActorRuntime>
{
	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		var inventory = world.ItemInventory ?? throw new InvalidOperationException("Scrapping requires run inventory.");
		foreach (var core in cores)
			inventory.Remove(core.Id);
		return battleId is null
			? []
			: [new Record<BattleLootResourceAward>(new(battleId, Inventory.ScrapYieldFor(cores)))];
	}
	public void Undo(StarMap world, ActorRuntime runtime, string actorId)
	{
		var inventory = world.ItemInventory ?? throw new InvalidOperationException("Scrapping requires run inventory.");
		foreach (var core in cores)
			inventory.Register(core, actorId);
	}
}
