using GrimSpace.Core.Engine;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.Tests.World.StarSystem.Contracts;

namespace GrimSpace.Tests.World.StarSystem.Merchants;

[StarSystemTestSuite]
public sealed class CoreInventoryActionTests(StarMapFixture maps)
{
	[Fact]
	public void Replace_RequiresExpectedCoreDestroysItAndUndoRestoresBoth()
	{
		var (engine, actor, ship, inventory) = MerchantPurchaseTestHarness.CreateEngine(maps);
		var oldCore = Shield("old");
		var next = Shield("new");
		var slot = new CoreSlot(ECoreKind.Shield);
		inventory.Register(oldCore, actor);
		inventory.Register(next, actor);
		engine.Commit(new InstallCoreAction(actor, oldCore.Id, ship.Id, slot));
		var replacement = new InstallCoreAction(actor, next.Id, ship.Id, slot, oldCore.Id);
		var simulation = engine.CreateSimulation();
		Assert.False(simulation.TryEnqueue(replacement with { ExpectedCoreId = null }));
		Assert.False(simulation.TryEnqueue(replacement with { ExpectedCoreId = "stale" }));
		var alloy = engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy);

		Assert.True(simulation.TryEnqueue(replacement));
		Assert.False(simulation.World.ItemInventory!.TryGetItem(oldCore.Id, out _));
		Assert.Equal(next.Id, simulation.World.ItemInventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.Equal(oldCore.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		simulation.Dequeue();
		Assert.Equal(oldCore.Id, simulation.World.ItemInventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.Contains(simulation.World.ItemInventory.RootItems, item => item.Id == next.Id);

		engine.Commit(replacement);
		Assert.False(inventory.TryGetItem(oldCore.Id, out _));
		Assert.Equal(next.Id, inventory.Get(ship.Id).MountedCores[slot].Id);
		Assert.Equal(alloy, engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		var registry = PersistenceRegistry.CreateDefault();
		Assert.Equal(replacement, Assert.IsType<InstallCoreAction>(registry.Read(registry.Write(replacement))));
	}

	[Fact]
	public void Scrap_PaysThirtyTimesTierRejectsInstalledAndRestoresOnUndo()
	{
		var (engine, actor, ship, inventory) = MerchantPurchaseTestHarness.CreateEngine(maps);
		var mounted = Shield("mounted");
		var low = Shield("low");
		var high = Shield("high", 4);
		foreach (var core in new[] { mounted, low, high })
			inventory.Register(core, actor);
		engine.Commit(new InstallCoreAction(actor, mounted.Id, ship.Id, new CoreSlot(ECoreKind.Shield)));
		var simulation = engine.CreateSimulation();
		Assert.False(simulation.TryEnqueue(new ScrapCoresAction(actor, [low.Id, mounted.Id])));
		Assert.False(simulation.TryEnqueue(new ScrapCoresAction(actor, [low.Id, low.Id])));
		var action = new ScrapCoresAction(actor, [low.Id, high.Id]);
		var before = engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy);
		var industrialCores = engine.World.PlayerResources.GetBalance(ResourceId.IndustrialCore);

		Assert.True(simulation.TryEnqueue(action));
		Assert.Equal(before + 150, simulation.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(industrialCores + 1, simulation.World.PlayerResources.GetBalance(ResourceId.IndustrialCore));
		Assert.False(simulation.World.ItemInventory!.TryGetItem(low.Id, out _));
		simulation.Dequeue();
		Assert.Equal(before, simulation.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(industrialCores, simulation.World.PlayerResources.GetBalance(ResourceId.IndustrialCore));
		Assert.True(simulation.World.ItemInventory!.TryGetItem(high.Id, out _));
		engine.Commit(action);
		Assert.Equal(before + 150, engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(industrialCores + 1, engine.World.PlayerResources.GetBalance(ResourceId.IndustrialCore));
		Assert.False(inventory.TryGetItem(high.Id, out _));
		Assert.True(inventory.TryGetItem(mounted.Id, out _));
		var registry = PersistenceRegistry.CreateDefault();
		Assert.Equal(action.CoreIds, Assert.IsType<ScrapCoresAction>(registry.Read(registry.Write(action))).CoreIds);
	}

	[Theory]
	[InlineData(1, 30, 0)]
	[InlineData(2, 60, 0)]
	[InlineData(3, 90, 0)]
	[InlineData(4, 120, 1)]
	public void ScrapYield_UsesTierAlloyAndOnlyTierFourReturnsAnIndustrialCore(
		int tier,
		int expectedAlloy,
		int expectedIndustrialCores)
	{
		var resources = Inventory.ScrapYieldFor(Shield($"yield-{tier}", tier));

		resources.TryGet(ResourceId.ScrapAlloy, out var alloy);
		resources.TryGet(ResourceId.IndustrialCore, out var industrialCores);
		Assert.Equal(expectedAlloy, alloy);
		Assert.Equal(expectedIndustrialCores, industrialCores);
	}

	[Fact]
	public void Scrap_RejectsResourceOverflowWithoutRemovingCore()
	{
		var (engine, actor, _, inventory) = MerchantPurchaseTestHarness.CreateEngine(maps);
		var core = Shield("overflow-yield", 4);
		inventory.Register(core, actor);
		var balance = engine.World.PlayerResources.GetBalance(ResourceId.IndustrialCore);
		Assert.True(engine.World.PlayerResources.TryApply(
			ResourceBundle.Of(ResourceId.IndustrialCore, int.MaxValue - balance)));

		Assert.False(engine.CreateSimulation().TryEnqueue(new ScrapCoresAction(actor, [core.Id])));
		Assert.True(inventory.TryGetItem(core.Id, out _));
		Assert.Equal(int.MaxValue, engine.World.PlayerResources.GetBalance(ResourceId.IndustrialCore));
	}

	[Fact]
	public void StashCap_RejectsThe101stCoreAndInstallingFreesOneSlot()
	{
		var (engine, actor, ship, inventory) = MerchantPurchaseTestHarness.CreateEngine(maps);
		for (var index = 0; index < 100; index++)
			inventory.Register(Shield($"stash-{index}"), actor);
		Assert.Throws<InvalidOperationException>(() => inventory.Register(Shield("overflow"), actor));
		Assert.Equal(100, inventory.StashCoresOwnedBy(actor).Count);
		var contract = CoreMerchantStockTests.BuildLead(engine.World, "cap-sale");
		Assert.True(engine.World.ContractRegistry.TryAdd(contract));
		engine.Commit(ContractActionTestContext.Accept(engine.World, actor, contract.Id));
		Assert.True(engine.World.PlayerResources.TryApply(ResourceBundle.Create(
			(ResourceId.Credits, 10_000), (ResourceId.ScrapAlloy, 10_000), (ResourceId.IndustrialCore, 100))));
		var offer = CoreMerchantStock.AvailableFor(engine.World, new LeadSaleMerchantEndpoint(contract.Id))[0];
		var purchase = new PurchaseCoreAction(actor, new LeadSaleMerchantEndpoint(contract.Id), offer.Slot, offer.Item.Id);
		Assert.False(engine.CreateSimulation().TryEnqueue(purchase));

		engine.Commit(new InstallCoreAction(actor, "stash-0", ship.Id, new CoreSlot(ECoreKind.Shield)));
		Assert.Equal(99, inventory.StashCoresOwnedBy(actor).Count);
		Assert.True(engine.CreateSimulation().TryEnqueue(purchase));
		engine.Commit(purchase);
		Assert.Equal(100, inventory.StashCoresOwnedBy(actor).Count);
		Assert.Equal("stash-0", inventory.Get(ship.Id).MountedCores[new CoreSlot(ECoreKind.Shield)].Id);
	}

	private static CoreItem Shield(string id, int tier = 1) =>
		new(id, ECoreKind.Shield, tier,
			CoreModifierCatalog.RollableModifiersFor(ECoreKind.Shield).Take(tier)
				.Select(modifier => new CoreModifier(modifier.Kind,
					CoreModifierCatalog.ValueBandFor(modifier.Kind).Minimum)).ToArray());
}
