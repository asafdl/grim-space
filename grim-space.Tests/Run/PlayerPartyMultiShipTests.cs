using GrimSpace.Battle;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Player;
using GrimSpace.Core.Ids;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Presentation.Scene;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Generation;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.FleetSpawner;
using GrimSpace.World.StarSystem.Poi.Concrete;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Tests.World.StarSystem.Merchants;
using GrimSpace.Tests.World.StarSystem.Poi;
using FleetType = GrimSpace.World.StarSystem.Units.EType;
using BattleUnitType = GrimSpace.Units.Enums.EType;
using RunState = GrimSpace.Run.State;

namespace GrimSpace.Tests.Run;

[IntegrationTestSuite]
public sealed class PlayerPartyMultiShipTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DeferredEnemyFirstBattleWaitsForPresentationStart(bool restore)
	{
		using var run = RunState.CreateNewRun(42);
		var playerId = run.GetFieldedShipIds()[0];
		var encounter = new BattleEncounter
		{
			Id = "deferred-enemy-first",
			Seed = 11,
			Objective = EObjective.EliminateOpponents,
			Spawns =
			[
				BattleSpawnTestKit.Create(
					run.ItemInventory.Get(playerId).Clone(), ETeam.Player,
					new Coord(5, 7, 10), new UserExecutionAgent()),
				BattleSpawnTestKit.Create(
					"buzz", BattleUnitType.Buzz, ETeam.Enemy,
					new Coord(19, 11, 4), new AiController()),
			],
		};
		run.ActiveBattle = encounter;
		using var prepared = BattleOrchestrator.PrepareFromEncounter(encounter);
		var registry = PersistenceRegistry.CreateDefault();
		using var restoredRun = restore
			? RunState.FromSnapshot(run.CaptureSnapshot(registry, prepared.Engine.World), registry)
			: null;
		using var battle = (restoredRun ?? run).CreateActiveBattleOrchestrator(start: false);
		var phases = new List<EBattlePhase>();
		var phasesGate = new object();
		battle.PhaseChanged += phase =>
		{
			lock (phasesGate)
				phases.Add(phase);
		};

		Assert.Equal(EBattlePhase.Preloaded, battle.Phase);
		Assert.Null(battle.PendingReplay);
		Assert.False(battle.PlayerAgent.IsPlanning);

		battle.Start("presentation ready");

		EBattlePhase[] seen;
		lock (phasesGate)
			seen = [.. phases];

		Assert.NotEmpty(seen);
		Assert.Equal(EBattlePhase.Resolving, seen[0]);
		Assert.All(seen, phase => Assert.True(phase is EBattlePhase.Resolving or EBattlePhase.Replaying));
		Assert.True(battle.Phase is EBattlePhase.Resolving or EBattlePhase.Replaying);
	}

	[Fact]
	public void CreateActiveBattleOrchestrator_LeadsWithFirstDeployedPilotWhenBattleWorldIsRestored()
	{
		using var run = RunState.CreateNewRun(42);
		var first = run.GetFieldedShipIds()[0];
		var secondId = TypedIdGenerator.NextId("fighter");
		Assert.True(run.TryEnlistPlayerShip(new ShipSpawnDeclaration(secondId, BattleUnitType.Fighter)));
		var secondPilot = run.PilotRegistry.All.First(pilot => pilot.AssignedShipId == secondId);
		run.PilotRegistry.RecordDeployment([secondPilot.Id]);

		var encounter = new BattleEncounter
		{
			Id = "multi-ship-restore",
			Seed = 11,
			Objective = EObjective.EliminateOpponents,
			Spawns =
			[
				BattleSpawnTestKit.Create(
					run.ItemInventory.Get(first).Clone(),
					ETeam.Player,
					new Coord(3, 1, 1),
					new UserExecutionAgent()),
				BattleSpawnTestKit.Create(
					run.ItemInventory.Get(secondId).Clone(),
					ETeam.Player,
					new Coord(5, 1, 1),
					new UserExecutionAgent()),
				BattleSpawnTestKit.Create(
					"enemy",
					BattleUnitType.Fighter,
					ETeam.Enemy,
					new Coord(8, 1, 1),
					new AiController()),
			],
		};
		using var battle = BattleOrchestrator.FromEncounter(encounter, gridSize: 12);
		battle.Engine.World.battleResult = EBattleResult.Win;

		run.ActiveBattle = encounter;
		var registry = PersistenceRegistry.CreateDefault();
		var snapshot = run.CaptureSnapshot(registry, battle.Engine.World);
		using var restoredRun = RunState.FromSnapshot(snapshot, registry);

		using var orchestrator = restoredRun.CreateActiveBattleOrchestrator();

		Assert.Equal(secondId, orchestrator.ActivePlayerId);
		Assert.NotEqual(first, orchestrator.ActivePlayerId);
	}

	[Fact]
	public void CreateNewRun_MerchantPurchaseAppliesToTargetShipOnly()
	{
		using var run = RunState.CreateNewRun(42);
		var first = run.GetFieldedShipIds()[0];
		var secondId = TypedIdGenerator.NextId("fighter");
		Assert.True(run.TryEnlistPlayerShip(new ShipSpawnDeclaration(secondId, BattleUnitType.Fighter)));

		var selected = run.ItemInventory.Get(secondId);
		selected.CurrentHullPoints = 1;
		run.ItemInventory.Update(selected);
		var offering = MerchantPurchaseTestHarness.RepairHull;
		SeedResources(run.StarSystem.Map, credits: 500, scrap: 500);
		var before = run.ItemInventory.Get(secondId).Clone();
		var runtime = run.StarSystem.RuntimeFor(RunState.PlayerFleetUnitId);
		var action = MerchantPurchaseTestHarness.CreateQuotedPurchase(
			run.StarSystem.Map,
			RunState.PlayerFleetUnitId,
			new FacilityMerchantEndpoint(
				SupplySystemPlan.Copper.TradeHubPoiId,
				"poi-trade-dockyard",
				FacilityOperator.HealingStationName),
			EMerchantCatalog.Healing,
			offering,
			default,
			before);
		Assert.True(PurchaseActionDef.Instance.IsLegal(action, run.StarSystem.Map, runtime));

		run.StarSystem.CommitSetup(action);

		var repaired = run.ItemInventory.Get(secondId);
		var untouched = run.ItemInventory.Get(first);
		Assert.Equal(repaired.Loadout.BaseHullPoints, repaired.CurrentHullPoints);
		Assert.Equal(untouched.Loadout.BaseHullPoints, untouched.CurrentHullPoints);
	}

	[Fact]
	public void FromSnapshot_RestoredMap_AcceptsShieldRechargePurchase()
	{
		using var run = RunState.CreateNewRun(42);
		var ship = run.ItemInventory.Get(run.GetFieldedShipIds()[0]);
		ship.CurrentShieldPoints.Fill(0);
		run.ItemInventory.Update(ship);

		var registry = PersistenceRegistry.CreateDefault();
		using var restored = RunState.FromSnapshot(run.CaptureSnapshot(registry), registry);
		SeedResources(restored.StarSystem.Map, credits: 5_000, scrap: 0);

		var before = restored.ItemInventory.Get(restored.GetFieldedShipIds()[0]).Clone();
		var runtime = restored.StarSystem.RuntimeFor(RunState.PlayerFleetUnitId);
		var action = MerchantPurchaseTestHarness.CreateQuotedPurchase(
			restored.StarSystem.Map,
			RunState.PlayerFleetUnitId,
			new FacilityMerchantEndpoint(
				SupplySystemPlan.Copper.TradeHubPoiId,
				"poi-trade-dockyard",
				FacilityOperator.HealingStationName),
			EMerchantCatalog.Healing,
			MerchantPurchaseTestHarness.RechargeAllShields,
			default,
			before);

		Assert.NotNull(restored.StarSystem.Map.ItemInventory);
		Assert.True(PurchaseActionDef.Instance.IsLegal(action, restored.StarSystem.Map, runtime));
	}

	[Fact]
	public void EngagementFactory_SpawnsEveryPartyShipInPlayerFleet()
	{
		using var run = RunState.CreateNewRun(42);
		var secondId = TypedIdGenerator.NextId("fighter");
		Assert.True(run.TryEnlistPlayerShip(new ShipSpawnDeclaration(secondId, BattleUnitType.Fighter)));

		var enemyFleet = CreateEnemyFleet(run);
		var playerFleet = run.StarSystem.Map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);
		var encounter = EngagementBattleFactory.Create(
			[playerFleet, enemyFleet],
			run.ItemInventory,
			seed: 3,
			id: "multi-ship-engagement",
			initiatorFleetId: playerFleet.State.Id);

		Assert.Equal(
			run.GetFieldedShipIds().OrderBy(id => id, StringComparer.Ordinal),
			encounter.Spawns
				.Where(spawn => spawn.Team == ETeam.Player)
				.Select(spawn => spawn.Ship.Id)
				.OrderBy(id => id, StringComparer.Ordinal));
	}

	private static Fleet CreateEnemyFleet(RunState run)
	{
		var map = run.StarSystem.Map;
		var pirate = ContractEnemySpawner.CreateAmbushFleet(
			new FleetSpawnSpec(
				FleetType.PirateFleet,
				EFaction.Pirates,
				42,
				[(BattleUnitType.RepurposedMiner, EShipGearTier.T0)]),
			new Coord(20, 0, 20),
			"multi-ship-pirate",
			"test");
		map.FleetRegistry.Add(pirate);
		foreach (var declaration in pirate.Registrations)
			run.ItemInventory.Register(declaration, pirate.State.Id);
		return pirate;
	}

	private static void SeedResources(StarMap map, int credits, int scrap)
	{
		var runtime = new ActorRuntime();
		new ChangeResourceEffect(
				TransactionSource.MerchantPurchase,
				ResourceBundle.Create(
					(ResourceId.Credits, credits),
					(ResourceId.ScrapAlloy, scrap)))
			.Apply(map, runtime, "seed");
	}
}
