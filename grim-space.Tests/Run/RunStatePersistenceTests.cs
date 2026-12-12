using System.Text.Json;
using System.Text.Json.Nodes;
using GrimSpace.Battle;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Education;
using GrimSpace.Math.Grid;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.Tutorials;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Specs;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Run.Persistence;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.Tests.World.StarSystem.Contracts;
using FleetType = GrimSpace.World.StarSystem.Units.EType;
using FleetTravel = GrimSpace.World.StarSystem.Units.FleetTravel;

namespace GrimSpace.Tests.Run;

[IntegrationTestSuite]
public sealed class RunStatePersistenceTests
{
	[Theory]
	[InlineData(false, 0.5)]
	[InlineData(true, 1.5)]
	public void NewRun_RoundTripsFleetIdentityAndDifficulty(bool tutorialsEnabled, double multiplier)
	{
		using var run = State.CreateNewRun(
			42, tutorialsEnabled, multiplier, "Test Fleet", "03-violet-wedge");
		var registry = PersistenceRegistry.CreateDefault();
		var document = SaveGameDocument.Create(
			"test", "map", run.CaptureSnapshot(registry), options: registry.Options);

		var snapshot = ReflectionJson.Read<RunStateSnapshotDto>(document.Payload, registry.Options);
		using var restored = State.FromSnapshot(snapshot, registry);

		Assert.Equal("Test Fleet", restored.FleetName);
		Assert.Equal("03-violet-wedge", restored.FleetFlagId);
		Assert.Equal(multiplier, restored.StarSystem.Map.DifficultyMultiplier);
		Assert.Equal(tutorialsEnabled, restored.Tutorials is not null);
	}

	[Fact]
	public void RegenerateMap_PreservesNewRunDifficultyAndIdentity()
	{
		using var run = State.CreateNewRun(42, false, 1.5, "Test Fleet", "03-violet-wedge");

		run.RegenerateMap(99);

		Assert.Equal(1.5, run.StarSystem.Map.DifficultyMultiplier);
		Assert.Equal("Test Fleet", run.FleetName);
		Assert.Equal("03-violet-wedge", run.FleetFlagId);
	}

	[Fact]
	public void RegenerateMap_PreservesRunOwnedState()
	{
		using var run = RunTestKit.CreateFighterSupportRun(tutorialsEnabled: true);
		var shipId = run.GetFieldedShipIds()
			.Single(id => run.ItemInventory.Get(id).Spec.Chassis == EType.Fighter);
		var ship = ShipInstance.FromSpec(
			shipId,
			FighterSpec.Instance,
			ShipCatalog.FullFighterLoadout());
		Assert.True(ship.TryWithUpgradedBaseHull(out ship));
		Assert.True(ship.TryWithUpgradedBaseShields(ESpatialOrientation.Forward, out ship));
		Assert.True(ship.TryWithDamageUpgraded(
			new AbilityMount(EAbilityKind.LightningCannon, ESpatialOrientation.Forward),
			out ship));
		Assert.True(ship.TryWithRangeUpgraded(
			new AbilityMount(EAbilityKind.LightningCannon, ESpatialOrientation.Forward),
			out ship));
		ship.CurrentHullPoints = 3;
		run.ItemInventory.Update(ship);
		Assert.True(run.PilotRegistry.TryGetForShip(shipId, out var pilot));
		var portraitId = pilot.PortraitId;
		run.TutorialState!.ActiveStepIndex = 2;
		run.TutorialState!.PendingTutorialGraduation = true;

		var previousMap = run.StarSystem.Map;
		run.RegenerateMap(99);

		Assert.NotSame(previousMap, run.StarSystem.Map);
		Assert.Equal(99, run.StarSystem.Map.Seed);
		Assert.Equal(2, run.GetFieldedShipIds().Count);
		Assert.Contains(shipId, run.GetFieldedShipIds());
		Assert.Same(ship, run.ItemInventory.Get(shipId));
		Assert.Equal(3, run.ItemInventory.Get(shipId).CurrentHullPoints);
		Assert.Equal(ship.Loadout.BaseHullPoints, run.ItemInventory.Get(shipId).Loadout.BaseHullPoints);
		Assert.Equal(
			ship.Loadout.HullUpgradeTier,
			run.ItemInventory.Get(shipId).Loadout.HullUpgradeTier);
		Assert.True(
			run.ItemInventory.Get(shipId).Loadout.BaseShieldPoints.Matches(
				ship.Loadout.BaseShieldPoints));
		Assert.True(
			run.ItemInventory.Get(shipId).Loadout.ShieldUpgradeTiers.Matches(
				ship.Loadout.ShieldUpgradeTiers));
		Assert.Equal(
			ship.Loadout.InstalledAbilities,
			run.ItemInventory.Get(shipId).Loadout.InstalledAbilities);
		Assert.True(run.PilotRegistry.TryGetForShip(shipId, out var pilotAfterRegen));
		Assert.Equal(portraitId, pilotAfterRegen.PortraitId);
		Assert.NotNull(run.Tutorials);
		Assert.Equal(2, run.TutorialState!.ActiveStepIndex);
		Assert.True(run.TutorialState.PendingTutorialGraduation);
		Assert.Contains(
			run.StarSystem.Map.FleetRegistry.FleetOf(State.PlayerFleetUnitId).Members,
			member => member.Id == shipId);
	}

	[Fact]
	public void ActiveBattle_PreservesEncounterIdentityInRunState()
	{
		using var run = State.CreateNewRun(42);
		var encounter = BattleEncounter.DevDefault(123);

		run.ActiveBattle = encounter;

		Assert.Same(encounter, run.ActiveBattle);
		Assert.StartsWith("engagement-", encounter.Id);
		Assert.Equal(123, run.ActiveBattle.Seed);
		Assert.Contains(
			run.ActiveBattle.Spawns,
			spawn => spawn.Ship.Spec.Chassis == EType.Fighter);
	}

	[Fact]
	public void SaveDocument_JsonRoundTripsRunWithActiveBattle()
	{
		using var run = RunTestKit.CreateFighterSupportRun(tutorialsEnabled: true);
		run.ActiveBattle = BattleEncounter.DevDefault(123);
		using var battle = BattleOrchestrator.FromEncounter(run.ActiveBattle);
		var registry = PersistenceRegistry.CreateDefault();
		var document = SaveGameDocument.Create(
			"test",
			"battle",
			run.CaptureSnapshot(registry, battle.Engine.World),
			options: registry.Options);

		var snapshot = ReflectionJson.Read<RunStateSnapshotDto>(document.Payload, registry.Options);
		using var restored = State.FromSnapshot(snapshot, registry);
		var restoredWorld = SaveDtoMapper.RestoreBattleWorld(snapshot.BattleWorld!, registry);

		Assert.Equal(run.GetFieldedShipIds(), restored.GetFieldedShipIds());
		Assert.Equal(run.ActiveBattle.Id, restored.ActiveBattle!.Id);
		Assert.Equal(run.ActiveBattle.Seed, restored.ActiveBattle.Seed);
		Assert.Equal(
			run.ActiveBattle.WorldHazards.Select(hazard => (hazard.Kind, hazard.Origin)),
			restored.ActiveBattle.WorldHazards.Select(hazard => (hazard.Kind, hazard.Origin)));
		Assert.Equal(
			battle.Engine.World.UnitRegistry.Ids.Order(),
			restoredWorld.UnitRegistry.Ids.Order());
	}

	[Fact]
	public void BattleSnapshotStoresTutorialCheckpointWithoutChangingLiveStep()
	{
		using var run = RunTestKit.CreateFighterSupportRun(tutorialsEnabled: true);
		run.ActiveBattle = BattleEncounter.DevDefault(123);
		using var battle = BattleOrchestrator.FromEncounter(run.ActiveBattle);
		var flow = new TutorialFlow(
			FirstBattleTutorial.Id,
			[
				new TutorialStep(FirstBattleTutorial.ShieldApproachTargetId, new TutorialDialogContent("Test", "Test")),
				new TutorialStep(FirstBattleTutorial.ShieldShotTargetId, new TutorialDialogContent("Test", "Test")),
			]);
		Assert.True(run.Tutorials!.TryStartFlow(flow));
		run.TutorialState!.ActiveStepIndex = 1;

		var snapshot = run.CaptureSnapshot(PersistenceRegistry.CreateDefault(), battle.Engine.World);

		Assert.Equal(0, snapshot.Tutorial!.ActiveStepIndex);
		Assert.Equal(1, run.TutorialState.ActiveStepIndex);
	}

	[Fact]
	public void PendingBattleOutcome_PreservesExactDropDataAcrossSaveLoad()
	{
		using var run = RunTestKit.CreateFighterSupportRun();
		var drop = new BattleItemDropFact(
			"enemy-miner",
			CoreItemRoller.RollAtTier("pending-outcome-core", ECoreKind.Shield, null, 2, 123),
			new Coord(9, 5, 5),
			UsedTutorialGuarantee: false);
		var outcome = new BattleOutcome(
			"pending-outcome-battle",
			EBattleResult.Win,
			[],
			BattleOutcome.EmptyPerformancePoints,
			[drop]);
		var registry = PersistenceRegistry.CreateDefault();
		var snapshot = run.CaptureSnapshot(registry) with { PendingBattleOutcome = outcome };
		var document = SaveGameDocument.Create(
			"pending-outcome",
			outcome.BattleId,
			snapshot,
			options: registry.Options);
		var decoded = ReflectionJson.Read<RunStateSnapshotDto>(document.Payload, registry.Options);

		using var restored = State.FromSnapshot(decoded, registry);
		var restoredDrop = Assert.Single(restored.PendingBattleOutcome!.PendingItemDrops);
		Assert.Equal(drop.TargetId, restoredDrop.TargetId);
		Assert.True(drop.Item.Matches(restoredDrop.Item));
		Assert.Equal(drop.DeathPosition, restoredDrop.DeathPosition);
		Assert.Equal(drop.UsedTutorialGuarantee, restoredDrop.UsedTutorialGuarantee);

		var legacyOutcomeJson = JsonSerializer.SerializeToNode(outcome, registry.Options)!.AsObject();
		legacyOutcomeJson.Remove("pendingItemDrops");
		var legacyOutcome = legacyOutcomeJson.Deserialize<BattleOutcome>(registry.Options)!;
		Assert.Empty(legacyOutcome.PendingItemDrops);
	}

	[Fact]
	public void Snapshot_RoundTripsStashedAndMountedCoreItems()
	{
		using var run = RunTestKit.CreateFighterSupportRun();
		var ship = run.ItemInventory.Get(run.GetFieldedShipIds().First());
		var mount = ship.Loadout.InstalledAbilities
			.Single(ability => ability.Kind == EAbilityKind.LightningCannon)
			.Mount;
		var mountedCore = new CoreItem(
			"mounted-lightning-core",
			ECoreKind.Weapon,
			1,
			[ new CoreModifier(ECoreModifierKind.WeaponDamageUpgradeTier, 1) ],
			EAbilityKind.LightningCannon);
		run.ItemInventory.Register(mountedCore, State.PlayerFleetUnitId);
		run.ItemInventory.EquipCore(mountedCore.Id, ship.Id, new CoreSlot(ECoreKind.Weapon, mount.Kind));
		var stashedCore = new CoreItem(
			"stashed-shield-core",
			ECoreKind.Shield,
			2,
			[
				new CoreModifier(ECoreModifierKind.ShieldFlatPoints, 30),
				new CoreModifier(ECoreModifierKind.ShieldPercent, 15),
			]);
		run.ItemInventory.Register(stashedCore, State.PlayerFleetUnitId);
		var registry = PersistenceRegistry.CreateDefault();

		var snapshot = run.CaptureSnapshot(registry);
		using var restored = State.FromSnapshot(snapshot, registry);

		var restoredMounted = Assert.IsType<CoreItem>(
			restored.ItemInventory.GetItem("mounted-lightning-core"));
		Assert.True(mountedCore.Matches(restoredMounted));
		var restoredStashed = Assert.IsType<CoreItem>(
			restored.ItemInventory.GetItem("stashed-shield-core"));
		Assert.True(stashedCore.Matches(restoredStashed));
		Assert.True(restored.ItemInventory.IsPlayerOwned("mounted-lightning-core"));
		Assert.True(restored.ItemInventory.IsPlayerOwned("stashed-shield-core"));
	}

	[Fact]
	public void Snapshot_RestoresRunOwnedStateAndBindings()
	{
		using var run = RunTestKit.CreateFighterSupportRun(tutorialsEnabled: true);
		var shipId = run.GetFieldedShipIds()
			.Single(id => run.ItemInventory.Get(id).Spec.Chassis == EType.Fighter);
		Assert.True(run.PilotRegistry.TryGetForShip(shipId, out var pilot));
		run.TutorialState!.ActiveStepIndex = 2;
		run.TutorialState!.PendingTutorialGraduation = true;
		run.ActiveBattle = BattleEncounter.DevDefault(123);
		run.StarSystem.SetStepped();
		var registry = PersistenceRegistry.CreateDefault();

		var snapshot = run.CaptureSnapshot(registry);
		using var restored = State.FromSnapshot(snapshot, registry);

		Assert.Equal(run.GetFieldedShipIds(), restored.GetFieldedShipIds());
		Assert.Equal(run.ItemInventory.Get(shipId).CurrentHullPoints, restored.ItemInventory.Get(shipId).CurrentHullPoints);
		Assert.True(restored.PilotRegistry.TryGetForShip(shipId, out var restoredPilot));
		Assert.Equal(pilot.Id, restoredPilot.Id);
		Assert.Equal(pilot.PortraitId, restoredPilot.PortraitId);
		Assert.Equal(pilot.ClassId, restoredPilot.ClassId);
		Assert.Equal(2, restored.TutorialState!.ActiveStepIndex);
		Assert.True(restored.Tutorials is not null);
		Assert.Equal(run.ActiveBattle!.Id, restored.ActiveBattle!.Id);
		Assert.Equal(ESimMode.Stepped, restored.StarSystem.SimMode);

		var restoredHunt = Assert.IsType<HuntObjective>(
			restored.StarSystem.Map.ContractRegistry.All
				.Single(contract => contract.IsStoryObjective)
				.Objective);
		Assert.All(
			restoredHunt.SpawnGroups[0].Spawn.Members,
			member => Assert.NotEqual(EType.Fighter, member.Chassis));
	}

	[Fact]
	public void Snapshot_RestoresActivePatrolFleetAndRoute()
	{
		using var run = State.CreateNewRun(42);
		var map = run.StarSystem.Map;
		var contractId = TutorialBeatContracts.OfferBeatA(map)!;
		run.StarSystem.CommitSetup(
			ContractActionTestContext.Accept(map, State.PlayerFleetUnitId, contractId));
		var pirate = map.FleetRegistry.All.Single(fleet => fleet.State.Type == FleetType.PirateFleet);

		run.StarSystem.AdvanceTick();
		var pirateJourney = Assert.IsType<FleetTravel.Journey>(pirate.State.Travel);
		var path = run.StarSystem.RuntimeFor(pirate.State.Id).CachedPath!;
		var registry = PersistenceRegistry.CreateDefault();

		var snapshot = run.CaptureSnapshot(registry);
		using var restored = State.FromSnapshot(snapshot, registry);

		Assert.True(restored.StarSystem.Map.ContractRegistry.TryGetState(contractId, out var contractState));
		Assert.Equal(EContractStatus.Active, contractState.Status);
		var restoredPirate = restored.StarSystem.Map.FleetRegistry.FleetOf(pirate.State.Id);
		var restoredJourney = Assert.IsType<FleetTravel.Journey>(restoredPirate.State.Travel);
		Assert.Equal(pirateJourney.Origin, restoredJourney.Origin);
		Assert.Equal(pirateJourney.Destination, restoredJourney.Destination);
		var restoredPath = restored.StarSystem.RuntimeFor(pirate.State.Id).CachedPath;
		Assert.NotNull(restoredPath);
		Assert.Equal(path.Legs.Length, restoredPath.Legs.Length);
		Assert.Equal(path.TotalLength, restoredPath.TotalLength);
	}

	[Fact]
	public void Snapshot_RestoredTutorialHuntBuildsNonFighterBattleShips()
	{
		using var run = State.CreateNewRun(42, tutorialsEnabled: true);
		var registry = PersistenceRegistry.CreateDefault();
		var snapshot = run.CaptureSnapshot(registry);
		using var restored = State.FromSnapshot(snapshot, registry);

		var contract = restored.StarSystem.Map.ContractRegistry.All
			.Single(candidate => candidate.IsStoryObjective);
		var spawned = ContractEnemySpawner.SpawnForContract(
			contract,
			restored.StarSystem.Map,
			"test-member");
		var enemyFleet = Assert.Single(spawned.Fleets);
		foreach (var declaration in enemyFleet.Registrations)
			restored.ItemInventory.Register(declaration, enemyFleet.State.Id);

		var playerFleet = restored.StarSystem.Map.FleetRegistry.FleetOf(
			State.PlayerFleetUnitId);
		var encounter = EngagementBattleFactory.Create(
			[playerFleet, enemyFleet],
			restored.ItemInventory,
			seed: 42,
			id: "restored-tutorial-hunt",
			initiatorFleetId: playerFleet.State.Id);

		Assert.All(
			encounter.Spawns.Where(spawn => spawn.Team == ETeam.Enemy),
			spawn => Assert.NotEqual(EType.Fighter, spawn.Ship.Spec.Chassis));
	}

}
