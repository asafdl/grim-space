using System.Text.Json;
using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Ids;
using GrimSpace.Units.Maneuvering;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Run;
using GrimSpace.Run.Persistence;
using GrimSpace.Tutorials;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Encounter;
using GrimSpace.World.Factions;
using GrimSpace.Tests.World.StarSystem.Merchants;
using GrimSpace.Tests.World.StarSystem.Traffic;
using BattleUnitState = GrimSpace.Battle.Units.State;
using FleetTravel = GrimSpace.World.StarSystem.Units.FleetTravel;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Poi.Concrete;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.Application;
using GrimSpace.Battle.Player;

namespace GrimSpace.Tests.Run;

[IntegrationTestSuite]
public sealed class SaveGamePersistenceTests
{
	[Fact]
	public void FileSystemStorage_RoundTripsDocument()
	{
		var directory = Directory.CreateTempSubdirectory();
		try
		{
			var storage = new FileSystemSaveGameStorage(
				Path.Combine(directory.FullName, "saves", "save.json"));
			var document = SaveGameDocument.Create(
				"0.1.0",
				"map",
				new { tick = 12, marker = "round-trip" });

			Assert.Equal(SaveStorageResult.Success, storage.TryWrite(document));
			Assert.True(storage.Exists());
			Assert.Equal(SaveStorageResult.Success, storage.TryRead(out var loaded));
			Assert.NotNull(loaded);
			Assert.Equal(document.FormatVersion, loaded.FormatVersion);
			Assert.Equal(document.GameVersion, loaded.GameVersion);
			Assert.Equal("round-trip", loaded.Payload.GetProperty("marker").GetString());
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	[Fact]
	public void FileSystemStorage_TruncatedFileIsCorrupt()
	{
		var directory = Directory.CreateTempSubdirectory();
		try
		{
			var path = Path.Combine(directory.FullName, "save.json");
			File.WriteAllText(path, "{\"formatVersion\":1,\"payload\":");
			var storage = new FileSystemSaveGameStorage(path);

			Assert.Equal(SaveStorageResult.Corrupt, storage.TryRead(out var loaded));
			Assert.Null(loaded);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	[Fact]
	public void FileSystemStorage_FailedWriteLeavesExistingDocument()
	{
		var directory = Directory.CreateTempSubdirectory();
		try
		{
			var path = Path.Combine(directory.FullName, "save.json");
			var storage = new FileSystemSaveGameStorage(path);
			var original = SaveGameDocument.Create("0.1.0", "map", new { marker = "old" });
			Assert.Equal(SaveStorageResult.Success, storage.TryWrite(original));

			using var blocker = new FileStream(
				$"{path}.tmp",
				FileMode.OpenOrCreate,
				FileAccess.Read,
				FileShare.None);
			var replacement = SaveGameDocument.Create("0.1.0", "map", new { marker = "new" });

			Assert.Equal(SaveStorageResult.Failed, storage.TryWrite(replacement));
			Assert.Equal(SaveStorageResult.Success, storage.TryRead(out var loaded));
			Assert.Equal("old", loaded!.Payload.GetProperty("marker").GetString());
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	[Fact]
	public void SaveLoadResult_RejectsUnknownFormatVersion()
	{
		var document = SaveGameDocument.Create("0.1.0", "map", new { marker = "version" })
			with { FormatVersion = SaveGameDocument.CurrentFormatVersion + 1 };

		Assert.Equal(
			LoadResult.UnsupportedFormat,
			SaveLoadResult.Classify(
				SaveStorageResult.Success,
				document));
	}

	[Fact]
	public void SaveLoadResult_RejectsPreviousFormatVersion()
	{
		var document = SaveGameDocument.Create("0.1.0", "map", new { marker = "version" })
			with { FormatVersion = SaveGameDocument.CurrentFormatVersion - 1 };

		Assert.Equal(
			LoadResult.UnsupportedFormat,
			SaveLoadResult.Classify(SaveStorageResult.Success, document));
		Assert.Equal(19, SaveGameDocument.CurrentFormatVersion);
	}

	[Fact]
	public void SaveLoadResult_CanApplyExplicitGameVersionPolicy()
	{
		var document = SaveGameDocument.Create("2.0.0", "map", new { marker = "version" });

		Assert.Equal(
			LoadResult.IncompatibleGameVersion,
			SaveLoadResult.Classify(
				SaveStorageResult.Success,
				document,
				isGameVersionCompatible: version => version == "1.0.0"));
		Assert.Equal(
			LoadResult.Success,
			SaveLoadResult.Classify(
				SaveStorageResult.Success,
				document));
	}

	[Fact]
	public void PolicyAllowsStablePlayerInputGateAndBlocksUnsafeStates()
	{
		var stable = new SaveGateState(
			HasActiveRun: true,
			StrategicWaitingForPlayerInput: true,
			StrategicResolvingAction: false,
			StrategicHasUncommittedPlayerBatch: false,
			BattleResolving: false,
			BattleReplaying: false,
			SceneTransitioning: false);
		Assert.Equal(SaveBlockReason.None, SaveLoadPolicy.CanSave(stable));

		Assert.Equal(
			SaveBlockReason.ResolvingBattle,
			SaveLoadPolicy.CanSave(stable with { BattleResolving = true }));
		Assert.Equal(
			SaveBlockReason.UncommittedPlayerBatch,
			SaveLoadPolicy.CanSave(stable with { StrategicHasUncommittedPlayerBatch = true }));
		Assert.Equal(
			SaveBlockReason.ReplayingBattle,
			SaveLoadPolicy.CanSave(stable with { BattleReplaying = true }));
	}

	[Fact]
	public void AutosaveSchedulerSignalsAtIntervalAndRetainsRemainder()
	{
		var scheduler = new AutosaveScheduler(10);

		Assert.False(scheduler.Advance(4));
		Assert.True(scheduler.Advance(6));
		Assert.False(scheduler.Advance(9));
		Assert.True(scheduler.Advance(1));
	}

	[Fact]
	public void AutosaveSchedulerRejectsInvalidTiming()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new AutosaveScheduler(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => new AutosaveScheduler(double.NaN));

		var scheduler = new AutosaveScheduler(10);
		Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.Advance(-1));
	}

	[Fact]
	public void RegistryRejectsUnknownDiscriminator()
	{
		var registry = new PersistenceRegistry();
		registry.Register(
			"marker",
			element => element.GetProperty("value").GetString()!,
			value => JsonSerializer.SerializeToElement(new { value }));

		var encoded = registry.Write("value");
		Assert.Equal("value", registry.Read(encoded));
		Assert.Throws<InvalidDataException>(() =>
			registry.Read(JsonSerializer.SerializeToElement(new
			{
				type = "unknown",
				payload = new { },
			})));
	}

	[Fact]
	public void ReflectionJson_RoundTripsDataUsingStableCamelCaseNames()
	{
		var value = new ReflectionSample("sample-id", 7);

		var json = ReflectionJson.Write(value);
		var restored = ReflectionJson.Read<ReflectionSample>(json);

		Assert.Equal(value, restored);
		Assert.Equal(
			["sampleId", "retryCount"],
			json.EnumerateObject().Select(property => property.Name).ToArray());
	}

	[Fact]
	public void ReflectionJson_RoundTripsPolymorphicPayloadWhenConcreteTypeIsProvided()
	{
		object value = new ReflectionSample("sample-id", 7);

		var json = ReflectionJson.Write(value);
		var restored = ReflectionJson.Read(json, value.GetType());

		Assert.Equal(value, Assert.IsType<ReflectionSample>(restored));
	}

	[Fact]
	public void ReflectionJson_MapsMatchingObjectShapeToAnotherType()
	{
		var mapped = ReflectionJson.Map<ReflectionTarget>(
			new ReflectionSample("sample-id", 7));

		Assert.Equal(new ReflectionTarget("sample-id", 7), mapped);
	}

	[Fact]
	public void ReflectionJson_MapsValueTupleMembersToDtoProperties()
	{
		(ResourceId Id, int Balance) balance = (ResourceId.Credits, 42);

		var mapped = ReflectionJson.Map<ResourceBalanceDto>(balance);

		Assert.Equal(ResourceId.Credits, mapped.Id);
		Assert.Equal(42, mapped.Balance);
	}

	[Fact]
	public void DefaultRegistry_RoundTripsBattleActionAndRecord()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var action = new VoidBombAction("ship", ESpatialOrientation.Forward, "void-bomb-1");
		var record = new Record<Transaction>(
			new Transaction("test", ResourceBundle.Of(ResourceId.Credits, 2)));

		Assert.Equal(action, registry.Read(registry.Write(action)));
		Assert.Equal(record, registry.Read(registry.Write(record)));
	}

	[Fact]
	public void StingAction_RoundTripsThroughDefaultRegistry()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var action = new StingAction("buzz", ESpatialOrientation.Retro);

		Assert.Equal(action, registry.Read(registry.Write(action)));
	}

	[Fact]
	public void DefaultRegistry_RoundTripsMerchantShipPurchaseRecord()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var before = ShipInstance.FromCatalog("ship-1", EType.Fighter);
		var after = before.Clone();
		var record = new Record<MerchantShipPurchase>(
			new MerchantShipPurchase(
				before.Id,
				before,
				after,
				ResourceBundle.Of(ResourceId.ScrapAlloy, 12),
				"offer-1"));

		var restored = Assert.IsType<Record<MerchantShipPurchase>>(registry.Read(registry.Write(record)));
		Assert.Equal(record.Value.ShipId, restored.Value.ShipId);
		Assert.Equal(record.Value.OfferId, restored.Value.OfferId);
		Assert.Equal(record.Value.Cost, restored.Value.Cost);
		Assert.True(runShipRegistryMatches(before, restored.Value.Before));
		Assert.True(runShipRegistryMatches(after, restored.Value.After));

		static bool runShipRegistryMatches(ShipInstance expected, ShipInstance actual) =>
			expected.Id == actual.Id
			&& expected.Spec.Chassis == actual.Spec.Chassis
			&& expected.CurrentHullPoints == actual.CurrentHullPoints
			&& expected.Loadout.BaseHullPoints == actual.Loadout.BaseHullPoints
			&& expected.Loadout.InstalledAbilities.SequenceEqual(actual.Loadout.InstalledAbilities);
	}

	[Fact]
	public void DefaultRegistry_RoundTripsMerchantPurchaseTarget()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var before = ShipInstance.FromCatalog("ship-1", EType.Fighter);
		var quotedCost = ResourceBundle.Create(
			(ResourceId.Credits, 120),
			(ResourceId.ScrapAlloy, 40));
		var action = new PurchaseAction(
			"player",
			new FacilityMerchantEndpoint("trade-hub", "dockyard", "merchant"),
			EMerchantCatalog.Healing,
			new MerchantCatalog.Offering(MerchantCatalog.Kind.RepairHull),
			default,
			before,
			quotedCost);

		var restored = Assert.IsType<PurchaseAction>(registry.Read(registry.Write(action)));

		Assert.Equal(action.QuotedCost, restored.QuotedCost);
		Assert.Equal(action.Offering, restored.Offering);
		Assert.Equal(action.Target, restored.Target);
		Assert.Equal(action.Before.Id, restored.Before.Id);
		Assert.Equal(
			action.Before.Loadout.InstalledAbilities,
			restored.Before.Loadout.InstalledAbilities);
		Assert.True(action.Before.Loadout.BaseShieldPoints.Matches(
			restored.Before.Loadout.BaseShieldPoints));
		Assert.IsType<FacilityMerchantEndpoint>(restored.Endpoint);
	}

	[Fact]
	public void DefaultRegistry_RoundTripsLeadSaleMerchantEndpoint()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var before = ShipInstance.FromCatalog("ship-1", EType.Fighter);
		var action = new PurchaseAction(
			"player",
			new LeadSaleMerchantEndpoint("lead-contract-1"),
			EMerchantCatalog.Healing,
			new MerchantCatalog.Offering(MerchantCatalog.Kind.RepairHull),
			default,
			before,
			ResourceBundle.Of(ResourceId.Credits, 50));

		var restored = Assert.IsType<PurchaseAction>(registry.Read(registry.Write(action)));

		var endpoint = Assert.IsType<LeadSaleMerchantEndpoint>(restored.Endpoint);
		Assert.Equal("lead-contract-1", endpoint.ContractId);
	}

	[Fact]
	public void DefaultRegistry_RoundTripsRemoveHazardAction()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var action = new RemoveHazardAction("player-ship", "goop-test-1");

		Assert.Equal(action, registry.Read(registry.Write(action)));
	}

	[Fact]
	public void DefaultRegistry_RoundTripsStrategicComplexAction()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var path = TransitPath.FromPoints(
			[new Coord(0, 0, 0), new Coord(1, 0, 0)],
			[1d, 1d]);
		var action = new MoveAction("fleet", "fleet", new Coord(1, 0, 0), path);

		var restored = Assert.IsType<MoveAction>(registry.Read(registry.Write(action)));
		Assert.Equal(action.ActorId, restored.ActorId);
		Assert.Equal(action.UnitId, restored.UnitId);
		Assert.Equal(action.Destination, restored.Destination);
		Assert.Equal(action.Path.Legs.Length, restored.Path.Legs.Length);
		Assert.Equal(action.Path.Legs[0].Points.ToArray(), restored.Path.Legs[0].Points.ToArray());
		Assert.Equal(action.Path.Legs[0].SpeedMultiplier, restored.Path.Legs[0].SpeedMultiplier);
		Assert.Equal(action.Path.Legs[0].Length, restored.Path.Legs[0].Length);
	}

	[Fact]
	public void DefaultRegistry_RoundTripsContractActionsWithoutDelegates()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var actions = new IAction[]
		{
			new AcceptContractAction("fleet", "contract", "spawn"),
			new DeclineContractAction("fleet", "contract"),
			new CompleteDeliveryFacilityLegAction("fleet", "poi", "facility", "operator", "contract", 0),
			new InvestigateWreckageAction("fleet", "contract"),
			new ReachWreckageAction("fleet", "contract", "ambush-spawn"),
		};

		Assert.Collection(
			actions.Select(action => registry.Read(registry.Write(action))),
			restored => Assert.Equal(actions[0], restored),
			restored => Assert.Equal(actions[1], restored),
			restored => Assert.Equal(actions[2], restored),
			restored => Assert.Equal(actions[3], restored),
			restored => Assert.Equal(actions[4], restored));
	}

	[Fact]
	public void DefaultRegistry_RoundTripsFleetSpawnerAction()
	{
		var map = StarMap.Create(42);
		var fleet = map.FleetRegistry.All.First();
		var action = new MaintainFleetSpawnerAction(
			"fleet-spawner",
			0,
			[new FleetSpawnerAddition(fleet)]);
		var registry = PersistenceRegistry.CreateDefault();

		var restored = Assert.IsType<MaintainFleetSpawnerAction>(
			registry.Read(registry.Write(action)));

		var restoredFleet = Assert.Single(restored.Additions).Fleet;
		Assert.Equal(fleet.State.Id, restoredFleet.State.Id);
		Assert.Equal(fleet.Members.Select(member => member.Id), restoredFleet.Members.Select(member => member.Id));
	}

	[Fact]
	public void DefaultRegistry_RoundTripsResolveEngagementAction()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var action = new ResolveEngagementAction(
			"fleet",
			new BattleOutcome("battle", EBattleResult.Win, []),
			[new LootRoll("unit", EType.Fighter, ResourceBundle.Of(ResourceId.Credits, 3))],
			ResourceBundle.Of(ResourceId.Credits, 3));

		var restored = Assert.IsType<ResolveEngagementAction>(
			registry.Read(registry.Write(action)));
		Assert.Equal(action.InitiatorId, restored.InitiatorId);
		Assert.Equal(action.Outcome.BattleId, restored.Outcome.BattleId);
		Assert.Equal(action.Outcome.Result, restored.Outcome.Result);
		Assert.Empty(restored.Outcome.StateHandoffs);
		Assert.Equal(action.LootRolls, restored.LootRolls);
		Assert.Equal(action.LootTotal, restored.LootTotal);
	}

	[Fact]
	public void DefaultRegistry_RoundTripsSpawnFactsAsStateDto()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var ship = ShipCatalog.CreateInstance("miner", EType.RepurposedMiner);
		var state = BattleUnitState.FromShipInstance(
			ship,
			new Coord(2, 3, 4),
			Coord.Forward,
			Coord.Up,
			"parent");
		state.CurrentActionPoints = 4;
		state.FuelRemaining = 2;
		var record = new Record<SpawnFacts>(
			new SpawnFacts("source", "miner", EType.RepurposedMiner, state));

		var restored = Assert.IsType<Record<SpawnFacts>>(
			registry.Read(registry.Write(record)));
		Assert.Equal(record.Value.SourceId, restored.Value.SourceId);
		Assert.Equal(record.Value.TargetId, restored.Value.TargetId);
		Assert.Equal(record.Value.EntityType, restored.Value.EntityType);
		Assert.Equal(state.Id, restored.Value.SpawnedState.Id);
		Assert.Equal(state.Type, restored.Value.SpawnedState.Type);
		Assert.Equal(state.Position, restored.Value.SpawnedState.Position);
		Assert.Equal(state.Loadout.BaseHullPoints, restored.Value.SpawnedState.Loadout.BaseHullPoints);
		Assert.Equal(
			state.Loadout.InstalledAbilities.Count,
			restored.Value.SpawnedState.Loadout.InstalledAbilities.Count);
		Assert.Equal(state.CurrentHullPoints, restored.Value.SpawnedState.CurrentHullPoints);
		Assert.Equal(state.CurrentActionPoints, restored.Value.SpawnedState.CurrentActionPoints);
		Assert.Equal(state.FuelRemaining, restored.Value.SpawnedState.FuelRemaining);
		Assert.Equal(state.ParentId, restored.Value.SpawnedState.ParentId);
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsRegisteredTimelineEntries()
	{
		var registry = new PersistenceRegistry();
		registry.Register(
			"heading_turn",
			element => element.Deserialize<HeadingTurnAction>()!,
			value => JsonSerializer.SerializeToElement(value));

		var timeline = new Timeline();
		timeline.Clock.Set(4);
		var history = new HeadingTurnAction("a", EHeadingTurn.YawRight);
		var pending = new HeadingTurnAction("b", EHeadingTurn.YawLeft);
		timeline.Append(history);
		timeline.Schedule(2, pending);

		var dto = SaveDtoMapper.CaptureTimeline(timeline.ToSnapshot(), registry);
		var json = JsonSerializer.Serialize(dto);
		var restoredDto = JsonSerializer.Deserialize<TimelineSnapshotDto>(json)!;
		var restored = Timeline.From(SaveDtoMapper.RestoreTimeline(restoredDto, registry));

		Assert.Equal(4, restored.Clock.Current);
		Assert.Equal(history, Assert.Single(restored.History(4)));
		Assert.Equal(pending, Assert.Single(restored.TakePending(6)));
	}

	[Fact]
	public void PersistenceRegistry_RoundTripsContractBoardActionWithoutDelegateSerialization()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var contract = new Contract(
			"contract-1",
			new DeliveryObjective("pickup-poi", "poi-1", "facility-1", "operator"),
			EDangerLevel.Low,
			EFaction.Player,
			new ContractTerms(ResourceBundle.Of(ResourceId.Credits, 10)),
			new ContractNarrative("Delivery", "Deliver the cargo."));
		var action = new MaintainContractBoardAction(
			"contracts",
			4,
			[new ContractAddition(contract, 24)]);

		var restored = Assert.IsType<MaintainContractBoardAction>(
			registry.Read(registry.Write(action)));

		var addition = Assert.Single(restored.Additions);
		Assert.Equal(action.ActorId, restored.ActorId);
		Assert.Equal(action.Tick, restored.Tick);
		Assert.Equal(contract.Id, addition.Contract.Id);
		Assert.Equal(24, addition.ExpiresAtTick);
		Assert.Equal(
			typeof(DeliveryObjective),
			addition.Contract.Objective.GetType());
		Assert.NotNull(addition.Contract.Objective);
	}

	[Fact]
	public void PersistenceRegistry_RoundTripsMultiLegDeliveryObjective()
	{
		var registry = PersistenceRegistry.CreateDefault();
		var objective = new DeliveryObjective(
			"pickup-poi",
			new DeliveryRoute(
			[
				new FacilityDeliveryLeg("poi-a", "facility-a", "operator-a"),
				new FacilityDeliveryLeg("poi-b", "facility-b", "operator-b"),
			]));
		var contract = new Contract(
			"contract-route",
			objective,
			EDangerLevel.Low,
			EFaction.Player,
			new ContractTerms(ResourceBundle.Of(ResourceId.Credits, 10)),
			new ContractNarrative("Delivery", "Deliver the cargo."));
		var action = new MaintainContractBoardAction(
			"contracts",
			4,
			[new ContractAddition(contract, 24)]);

		var restored = Assert.IsType<MaintainContractBoardAction>(
			registry.Read(registry.Write(action)));
		var restoredObjective = Assert.IsType<DeliveryObjective>(
			Assert.Single(restored.Additions).Contract.Objective);

		Assert.Equal(objective.Route.Legs.Select(leg => leg.ToString()), restoredObjective.Route.Legs.Select(leg => leg.ToString()));
		Assert.Equal(2, restoredObjective.RouteLegCount);
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsIdentityStateAndLoadout()
	{
		var ship = ShipCatalog.CreateInstance("fighter-1", EType.Fighter);
		var cannon = new AbilityMount(EAbilityKind.LightningCannon, ESpatialOrientation.Forward);
		Assert.True(ship.TryWithDamageUpgraded(cannon, out ship));
		Assert.True(ship.TryWithRangeUpgraded(cannon, out ship));
		Assert.True(ship.TryWithUpgradedBaseHull(out ship));
		Assert.True(ship.TryWithUpgradedBaseShields(
			ESpatialOrientation.Forward,
			out ship));
		ship.CurrentHullPoints = 3;

		var captured = SaveDtoMapper.CaptureShip(ship);
		var capturedCannon = captured.InstalledAbilities.Single(
			ability => ability.Kind == EAbilityKind.LightningCannon);
		var restored = SaveDtoMapper.RestoreShip(captured);

		Assert.Equal(1, capturedCannon.DamageUpgradeTier);
		Assert.Equal(1, capturedCannon.RangeUpgradeTier);
		Assert.Equal(EAbilityKind.LightningCannon, capturedCannon.Kind);
		Assert.Equal(ship.Id, restored.Id);
		Assert.Equal(ship.Spec.Chassis, restored.Spec.Chassis);
		Assert.Equal(ship.CurrentHullPoints, restored.CurrentHullPoints);
		Assert.True(ship.CurrentShieldPoints.Matches(restored.CurrentShieldPoints));
		Assert.Equal(ship.Loadout.BaseHullPoints, restored.Loadout.BaseHullPoints);
		Assert.True(
			ship.Loadout.BaseShieldPoints.Matches(restored.Loadout.BaseShieldPoints));
		Assert.True(
			ship.Loadout.ShieldUpgradeTiers.Matches(restored.Loadout.ShieldUpgradeTiers));
		Assert.Equal(ship.Loadout.HullUpgradeTier, restored.Loadout.HullUpgradeTier);
		Assert.Equal(ship.Loadout.InstalledAbilities, restored.Loadout.InstalledAbilities);
	}

	[Fact]
	public void BuzzShip_RoundTripsSeededShieldsAndStingThroughJson()
	{
		var ship = ShipInstance.FromSpec(
			"buzz", ShipCatalog.SpecFor(EType.Buzz),
			ShipCatalog.LoadoutForTier(EType.Buzz, EShipGearTier.T0, rollSeed: 42));
		var options = PersistenceRegistry.CreateDefault().Options;
		var json = JsonSerializer.Serialize(SaveDtoMapper.CaptureShip(ship), options);
		var dto = JsonSerializer.Deserialize<ShipPersistenceDto>(json, options)!;

		var restored = SaveDtoMapper.RestoreShip(dto);

		Assert.Equal(EType.Buzz, restored.Spec.Chassis);
		Assert.True(ship.Loadout.BaseShieldPoints.Matches(restored.Loadout.BaseShieldPoints));
		Assert.True(ship.CurrentShieldPoints.Matches(restored.CurrentShieldPoints));
		Assert.Equal(ship.Loadout.InstalledAbilities, restored.Loadout.InstalledAbilities);
	}

	[Fact]
	public void BuzzBattleState_RoundTripsSpentStingCharge()
	{
		var state = BattleUnitState.FromShipInstance(
			ShipCatalog.CreateInstance("buzz", EType.Buzz), new Coord(5, 5, 5));
		var mount = new AbilityMount(EAbilityKind.Sting, ESpatialOrientation.Retro);
		state.MountRuntimeFor(mount).UsesRemaining = 0;
		state.Heat = 20;
		var options = PersistenceRegistry.CreateDefault().Options;
		var json = JsonSerializer.Serialize(SaveDtoMapper.CaptureBattleUnitState(state), options);
		var dto = JsonSerializer.Deserialize<BattleUnitStateDto>(json, options)!;

		var restored = SaveDtoMapper.RestoreBattleUnitState(dto);

		Assert.Equal(0, restored.UsesRemaining(mount));
		Assert.Equal(20, restored.Heat);
		Assert.Equal(state.FindInstalled(mount.Kind, mount.Facet)!.Spec,
			restored.FindInstalled(mount.Kind, mount.Facet)!.Spec);
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsStarMarketListings()
	{
		var map = StarMap.Create(42);
		var listing = map.Market.MerchantListings.First(candidate =>
			candidate.Id == "healing.repair_hull");
		listing.SetPricing(MerchantListingPricing.Fixed(
			ResourceBundle.Of(ResourceId.Credits, 999)));
		var registry = PersistenceRegistry.CreateDefault();

		var restored = SaveDtoMapper.RestoreStarMap(
			SaveDtoMapper.CaptureStarMap(map, registry),
			registry);
		var restoredListing = restored.Market.MerchantListings.First(candidate =>
			candidate.Id == "healing.repair_hull");

		Assert.True(restoredListing.Pricing.FixedCost.TryGet(ResourceId.Credits, out var credits));
		Assert.Equal(999, credits);
	}

	[Theory]
	[InlineData(0.5)]
	[InlineData(1.0)]
	[InlineData(1.5)]
	public void SaveDtoMapper_RoundTripsDifficultyMultiplier(double multiplier)
	{
		var map = StarMap.Create(42);
		map.DifficultyMultiplier = multiplier;
		var registry = PersistenceRegistry.CreateDefault();
		var document = SaveGameDocument.Create(
			"test", "map", SaveDtoMapper.CaptureStarMap(map, registry), options: registry.Options);

		var dto = ReflectionJson.Read<StarMapSaveDto>(document.Payload, registry.Options);
		var restored = SaveDtoMapper.RestoreStarMap(dto, registry);

		Assert.Equal(multiplier, restored.DifficultyMultiplier);
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsPlayerResources()
	{
		var map = StarMap.Create(42);
		var expectedCredits = map.PlayerResources.GetBalance(ResourceId.Credits) + 120;
		var expectedScrap = map.PlayerResources.GetBalance(ResourceId.ScrapAlloy) + 7;
		var fuelDelta = 55 - map.PlayerResources.GetBalance(ResourceId.Fuel);
		Assert.True(map.PlayerResources.TryApply(ResourceBundle.Create(
			(ResourceId.Credits, 120),
			(ResourceId.ScrapAlloy, 7),
			(ResourceId.Fuel, fuelDelta))));
		var registry = PersistenceRegistry.CreateDefault();

		var restored = SaveDtoMapper.RestoreStarMap(
			SaveDtoMapper.CaptureStarMap(map, registry),
			registry);

		Assert.Equal(expectedCredits, restored.PlayerResources.GetBalance(ResourceId.Credits));
		Assert.Equal(expectedScrap, restored.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(55, restored.PlayerResources.GetBalance(ResourceId.Fuel));
	}

	[Fact]
	public void SaveDtoMapper_OmitsContractOperatorPlacementPauses()
	{
		var map = StarMap.Create(42);
		var poi = map.PointsOfInterest.First();
		var facility = poi.Facilities.First();
		var facilityOperator = facility.Operators.First();
		poi.OperatorTemporaryRoles.PauseContractPlacement(
			facility.Id,
			facilityOperator.Name,
			untilTick: 151);
		var registry = PersistenceRegistry.CreateDefault();

		var restored = SaveDtoMapper.RestoreStarMap(
			SaveDtoMapper.CaptureStarMap(map, registry),
			registry);
		var restoredPoi = restored.GetPointOfInterest(poi.Id);

		Assert.False(restoredPoi.OperatorTemporaryRoles.IsContractPlacementPaused(
			facility.Id,
			facilityOperator.Name,
			currentTick: 150));
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsConcretePoiAndFacilityIdentity()
	{
		var map = StarMap.Create(42);
		var registry = PersistenceRegistry.CreateDefault();

		var dto = SaveDtoMapper.CaptureStarMap(map, registry);
		var restored = SaveDtoMapper.RestoreStarMap(dto, registry);

		Assert.Equal(
			map.PointsOfInterest.Select(poi => poi.GetType()),
			restored.PointsOfInterest.Select(poi => poi.GetType()));
		Assert.Equal(
			map.PointsOfInterest.Select(poi => poi.Id),
			restored.PointsOfInterest.Select(poi => poi.Id));

		foreach (var original in map.PointsOfInterest)
		{
			var copy = restored.PointsOfInterest.Single(poi => poi.Id == original.Id);
			Assert.Equal(
				original.Facilities.Select(facility => facility.Id),
				copy.Facilities.Select(facility => facility.Id));
			Assert.Equal(
				original.Facilities
					.SelectMany(facility => facility.Operators)
					.Select(operatorEntry => operatorEntry.Name),
				copy.Facilities
					.SelectMany(facility => facility.Operators)
					.Select(operatorEntry => operatorEntry.Name));
			Assert.Equal(
				original.Facilities.SelectMany(facility => facility.Operators),
				copy.Facilities.SelectMany(facility => facility.Operators));
		}

		var originalAdmin = Assert.IsType<AdministrativeCore>(
			map.PointsOfInterest.Single(poi => poi is AdministrativeCore));
		var restoredAdmin = Assert.IsType<AdministrativeCore>(
			restored.PointsOfInterest.Single(poi => poi is AdministrativeCore));
		Assert.Equal(originalAdmin.PhysicalForm, restoredAdmin.PhysicalForm);
	}

	[Fact]
	public void SaveDtoMapper_PreservesTutorialHuntChassisAfterMapRestore()
	{
		var map = StarMap.Create(42);
		var contractId = TutorialBeatContracts.OfferBeatA(map)!;
		var registry = PersistenceRegistry.CreateDefault();
		Assert.True(map.ContractRegistry.TryGet(contractId, out var originalContract));
		var original = Assert.IsType<HuntObjective>(
			originalContract.Objective);

		var restored = SaveDtoMapper.RestoreStarMap(
			SaveDtoMapper.CaptureStarMap(map, registry),
			registry);
		Assert.True(restored.ContractRegistry.TryGet(contractId, out var restoredContract));
		var restoredObjective = Assert.IsType<HuntObjective>(
			restoredContract.Objective);

		Assert.Equal(
			original.SpawnGroups[0].Spawn.Members,
			restoredObjective.SpawnGroups[0].Spawn.Members);
		Assert.All(
			restoredObjective.SpawnGroups[0].Spawn.Members,
			member => Assert.NotEqual(EType.Fighter, member.Chassis));

		var spawned = ContractEnemySpawner.SpawnForContract(
			restoredContract,
			restored,
			"test-member");
		Assert.All(
			spawned.Fleets.SelectMany(fleet => fleet.Registrations),
			registration => Assert.NotEqual(EType.Fighter, registration.Chassis));
	}

	[Fact]
	public void SaveDtoMapper_PreservesStoryContactAssignment()
	{
		var map = StarMap.Create(42);
		var contractId = TutorialBeatContracts.OfferBeatA(map)!;
		var registry = PersistenceRegistry.CreateDefault();

		var restored = SaveDtoMapper.RestoreStarMap(
			SaveDtoMapper.CaptureStarMap(map, registry),
			registry);

		var contact = Assert.Single(restored.PointsOfInterest
			.SelectMany(poi => poi.OperatorTemporaryRoles
				.Assignments(EFacilityOperatorRole.StoryContact)));
		Assert.Equal([contractId], contact.SourceIds);
	}

	[Fact]
	public void RestoreBattleWorld_PendingRemoveHazardPreservesRemainingLifetime()
	{
		const string playerId = "player";
		var playerPos = new Coord(5, 5, 5);
		// Avoid FromEncounter/Start: higher-init AI resolve races CaptureBattleWorld's live registry enum.
		using var battle = BattleOrchestrator.PrepareFromEncounter(
			new BattleEncounter
			{
				Id = "goop-persist-test",
				Seed = 1,
				Objective = EObjective.EliminateOpponents,
				Spawns =
				[
					BattleSpawnTestKit.Create(
						BattleSpawnTestKit.FighterWithGoopGun(playerId),
						ETeam.Player,
						playerPos,
						new UserExecutionAgent()),
					BattleSpawnTestKit.Create(
						"enemy",
						EType.Fighter,
						ETeam.Enemy,
						playerPos + Coord.Forward * 10,
						new UserExecutionAgent()),
				],
			},
			gridSize: 30);

		var world = battle.Engine.World;
		var player = world.StateOf(playerId);
		StateMountTestKit.GrantHeat(player, player.FindInstalled(EAbilityKind.GoopGun)!.Spec.HeatCost);
		var action = GoopGunDef.Instance.Bind(playerId, ESpatialOrientation.Retro);
		var runtime = new ActorRuntime();
		Assert.True(BattleTestApply.TryApplyOne(action, world, runtime, action.ActorId));

		var hazardId = action.GoopHazardId;
		Assert.True(world.NonUnits.ContainsKey(hazardId));
		Assert.True(world.Timeline.ContainsPending(pending =>
			pending is RemoveHazardAction remove
			&& remove.HazardId == hazardId
			&& remove.OwnerId == playerId));

		var registry = PersistenceRegistry.CreateDefault();
		var restored = SaveDtoMapper.RestoreBattleWorld(
			SaveDtoMapper.CaptureBattleWorld(world, registry),
			registry);

		Assert.True(restored.NonUnits.ContainsKey(hazardId));
		Assert.True(restored.Timeline.ContainsPending(pending =>
			pending is RemoveHazardAction remove
			&& remove.HazardId == hazardId
			&& remove.OwnerId == playerId));

		using var restoredBattle = BattleOrchestrator.FromSavedWorld(restored, playerId);
		var firstTick = restoredBattle.Engine.AdvanceTick();

		Assert.Contains(hazardId, restoredBattle.Engine.World.NonUnits.Keys);
		Assert.DoesNotContain(firstTick, entry => entry is RemoveHazardAction);

		var secondTick = restoredBattle.Engine.AdvanceTick();

		Assert.DoesNotContain(hazardId, restoredBattle.Engine.World.NonUnits.Keys);
		Assert.IsType<RemoveHazardAction>(
			secondTick.Single(entry => entry is RemoveHazardAction));
	}

	[Fact]
	public void RestoreBattleWorld_AsteroidTypedIdRestoresAsAsteroid()
	{
		var grid = BattleTestFixture.Grid();
		var cell = new Coord(3, 3, 3);
		var dto = new HazardSaveDto(
			"asteroid-test-rock",
			BattleActorIds.Terrain,
			cell,
			BodyFrame.WorldAligned(cell),
			[cell]);
		var worldDto = new BattleWorldSaveDto(
			"test",
			EObjective.EliminateOpponents,
			grid.Width,
			grid.Height,
			grid.Depth,
			[],
			[],
			EBattleResult.Ongoing,
			[],
			[dto],
			new TimelineSnapshotDto(0, [], []));

		var restored = SaveDtoMapper.RestoreBattleWorld(worldDto, new PersistenceRegistry());
		var asteroid = Assert.Single(restored.Asteroids);
		Assert.Contains(cell, asteroid.AbilityBlockingCells);
	}

	[Fact]
	public void BattleEncounterSave_RoundTripsAsteroidBeltResistance()
	{
		var cell = new Coord(3, 3, 3);
		var encounter = new BattleEncounter
		{
			Id = "asteroid-belt-save-test",
			Seed = 17,
			Objective = EObjective.EliminateOpponents,
			Spawns = [],
			WorldHazards =
			[
				new BattleHazardSpawn
				{
					Kind = EBattleHazardKind.AsteroidBelt,
					Origin = cell,
					Cells = new HashSet<Coord> { cell },
					DamageResistancePercent = 40,
				},
				new BattleHazardSpawn
				{
					Kind = EBattleHazardKind.AsteroidBelt,
					Origin = cell + Coord.Forward,
					Cells = new HashSet<Coord> { cell + Coord.Forward },
					DamageResistancePercent = 80,
				},
			],
		};

		var saved = SaveDtoMapper.CaptureBattleEncounter(encounter);
		var restored = SaveDtoMapper.RestoreBattleEncounter(saved);
		var grid = BattleTestFixture.Grid();
		var resistance = restored.WorldHazards
			.Select(hazard => Assert.IsType<AsteroidBelt>(hazard.CreateNonUnit(grid)))
			.Select(belt => belt.DamageResistancePercent);

		Assert.Equal(new[] { 40, 80 }, resistance);
		Assert.Equal(new int?[] { 40, 80 }, saved.Hazards.Select(hazard => hazard.DamageResistancePercent));
	}

	[Theory]
	[InlineData(null)]
	[InlineData(0)]
	[InlineData(60)]
	public void RestoreBattleEncounter_RejectsInvalidAsteroidBeltResistance(int? resistancePercent)
	{
		var cell = new Coord(3, 3, 3);
		var encounter = new BattleEncounter
		{
			Id = "asteroid-belt-invalid-encounter",
			Seed = 17,
			Objective = EObjective.EliminateOpponents,
			Spawns = [],
			WorldHazards =
			[
				new BattleHazardSpawn
				{
					Kind = EBattleHazardKind.AsteroidBelt,
					Origin = cell,
					Cells = new HashSet<Coord> { cell },
					DamageResistancePercent = 80,
				},
			],
		};
		var saved = SaveDtoMapper.CaptureBattleEncounter(encounter);

		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreBattleEncounter(
			saved with
			{
				Hazards = [Assert.Single(saved.Hazards) with
				{
					DamageResistancePercent = resistancePercent,
				}],
			}));
	}

	[Fact]
	public void BattleWorldSave_PreservesDegradedAndDestroyedAsteroidBelts()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var world = battle.Engine.World;
		var cell = new Coord(4, 5, 5);
		const string hazardId = "asteroidbelt-save-test";
		world.AddNonUnit(AsteroidBelt.Create(hazardId, cell, world.Grid, 80));
		var runtime = battle.Engine.ActorRuntimes.For("player");
		var registry = PersistenceRegistry.CreateDefault();

		_ = new ErodeAsteroidBeltCoverEffect(new HashSet<Coord> { cell })
			.Apply(world, runtime, "player");
		var degraded = SaveDtoMapper.RestoreBattleWorld(
			SaveDtoMapper.CaptureBattleWorld(world, registry),
			registry);
		Assert.Equal(40, degraded.AsteroidBeltAt(cell)!.DamageResistancePercent);

		_ = new ErodeAsteroidBeltCoverEffect(new HashSet<Coord> { cell })
			.Apply(degraded, runtime, "player");
		var destroyed = SaveDtoMapper.RestoreBattleWorld(
			SaveDtoMapper.CaptureBattleWorld(degraded, registry),
			registry);
		Assert.Null(destroyed.AsteroidBeltAt(cell));

		var change = new Record<AsteroidBeltChangedFacts>(
			new("player", hazardId, cell, 80, 40));
		Assert.Equal(change, registry.Read(registry.Write(change)));
	}

	[Theory]
	[InlineData(null)]
	[InlineData(0)]
	[InlineData(60)]
	public void RestoreBattleWorld_RejectsInvalidAsteroidBeltResistance(int? resistancePercent)
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var world = battle.Engine.World;
		var cell = new Coord(4, 5, 5);
		world.AddNonUnit(AsteroidBelt.Create("asteroidbelt-invalid-save", cell, world.Grid, 80));
		var registry = PersistenceRegistry.CreateDefault();
		var dto = SaveDtoMapper.CaptureBattleWorld(world, registry);
		var hazard = Assert.Single(dto.Hazards);

		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreBattleWorld(
			dto with { Hazards = [hazard with { DamageResistancePercent = resistancePercent }] },
			registry));
	}

	[Fact]
	public void RestoreBattleWorld_RejectsAsteroidBeltWithInvalidTerrainOrFootprint()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var world = battle.Engine.World;
		var cell = new Coord(4, 5, 5);
		world.AddNonUnit(AsteroidBelt.Create("asteroidbelt-invalid-metadata", cell, world.Grid, 40));
		var registry = PersistenceRegistry.CreateDefault();
		var dto = SaveDtoMapper.CaptureBattleWorld(world, registry);
		var hazard = Assert.Single(dto.Hazards);

		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreBattleWorld(
			dto with { Hazards = [hazard with { ActorId = "player" }] },
			registry));
		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreBattleWorld(
			dto with { Hazards = [hazard with { Cells = [cell, cell + Coord.Forward] }] },
			registry));
		Assert.Throws<InvalidDataException>(() => SaveDtoMapper.RestoreBattleWorld(
			dto with { Hazards = [hazard with { Frame = BodyFrame.WorldAligned(cell + Coord.Forward) }] },
			registry));
	}

	[Fact]
	public void OldEncounterWithoutAsteroidResistanceStillLoadsForOtherHazards()
	{
		var cell = new Coord(3, 3, 3);
		var encounter = new BattleEncounter
		{
			Id = "old-encounter-save",
			Seed = 17,
			Objective = EObjective.EliminateOpponents,
			Spawns = [],
			WorldHazards =
			[
				new BattleHazardSpawn
				{
					Kind = EBattleHazardKind.IonStorm,
					Origin = cell,
					Cells = new HashSet<Coord> { cell },
				},
			],
		};
		var options = new PersistenceRegistry().Options;
		var json = JsonSerializer.SerializeToNode(
			SaveDtoMapper.CaptureBattleEncounter(encounter),
			options)!;
		json["hazards"]!.AsArray()[0]!.AsObject().Remove("damageResistancePercent");
		var loadedDto = JsonSerializer.Deserialize<BattleEncounterSaveDto>(json, options)!;

		var restored = SaveDtoMapper.RestoreBattleEncounter(loadedDto);

		Assert.Null(Assert.Single(restored.WorldHazards).DamageResistancePercent);
	}

	[Fact]
	public void BattleEncounterSave_UsesDefaultGridWithoutSizeMetadata()
	{
		var encounter = BattleEncounter.DevDefault(seed: 22);
		var saved = SaveDtoMapper.CaptureBattleEncounter(encounter);
		var json = JsonSerializer.SerializeToNode(saved, new PersistenceRegistry().Options)!.AsObject();
		Assert.False(json.ContainsKey("gridSize"));
		var restored = SaveDtoMapper.RestoreBattleEncounter(saved);
		using var battle = BattleOrchestrator.FromEncounter(restored);
		var grid = battle.Engine.World.Grid;
		Assert.Equal((20, 20, 20), (grid.Width, grid.Height, grid.Depth));
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsBattleWorldState()
	{
		using var orchestrator = BattleOrchestrator.FromEncounter(
			BattleEncounter.DevDefault(seed: 22), gridSize: 24);
		var registry = new PersistenceRegistry();
		var dto = SaveDtoMapper.CaptureBattleWorld(orchestrator.Engine.World, registry);
		var restored = SaveDtoMapper.RestoreBattleWorld(dto, registry);

		Assert.Equal(dto.BattleId, restored.BattleId);
		Assert.Equal(dto.Objective, restored.Objective);
		Assert.Equal(dto.GridWidth, restored.Grid.Width);
		Assert.Equal(dto.GridHeight, restored.Grid.Height);
		Assert.Equal(dto.GridDepth, restored.Grid.Depth);
		Assert.Equal((24, 24, 24), (restored.Grid.Width, restored.Grid.Height, restored.Grid.Depth));
		Assert.Equal(dto.Units.Count, restored.UnitRegistry.All.Count());
		Assert.Equal(dto.Hazards.Count, restored.NonUnits.Count);
		foreach (var nonUnit in restored.NonUnits.Values)
			Assert.Equal(dto.Hazards.Single(saved => saved.Id == nonUnit.Id).Id, nonUnit.Id);
		Assert.Equal(
			dto.EngagedShipIds.OrderBy(id => id),
			restored.EngagedShipIds.OrderBy(id => id));
		using var restoredOrchestrator =
			BattleOrchestrator.FromSavedWorld(restored, orchestrator.PlayerId);
		Assert.All(restoredOrchestrator.Engine.World.UnitRegistry.All, unit =>
			Assert.True(unit.ExecutionAgent.IsInitialized));
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsManeuverPointState()
	{
		using var orchestrator = BattleOrchestrator.FromEncounter(
			BattleEncounter.DevDefault(seed: 22));
		var player = orchestrator.Engine.World.StateOf(orchestrator.PlayerId);
		player.CurrentManeuverPoints = 1;
		player.Maneuverability = player.Maneuverability.WithBudgets(
			player.Maneuverability.BaseActionPoints,
			2);
		var registry = new PersistenceRegistry();

		var restored = SaveDtoMapper.RestoreBattleWorld(
			SaveDtoMapper.CaptureBattleWorld(orchestrator.Engine.World, registry),
			registry);
		var restoredPlayer = restored.StateOf(orchestrator.PlayerId);

		Assert.Equal(1, restoredPlayer.CurrentManeuverPoints);
		Assert.Equal(2, restoredPlayer.Maneuverability.BaseManeuverPoints);
	}

	[Fact]
	public void SaveDtoMapper_RoundTripsBattleInitiative()
	{
		using var orchestrator = BattleOrchestrator.FromEncounter(
			BattleEncounter.DevDefault(seed: 22));
		var player = orchestrator.Engine.World.StateOf(orchestrator.PlayerId);
		player.Initiative = 99;
		var registry = new PersistenceRegistry();

		var restored = SaveDtoMapper.RestoreBattleWorld(
			SaveDtoMapper.CaptureBattleWorld(orchestrator.Engine.World, registry),
			registry);

		Assert.Equal(99, restored.StateOf(orchestrator.PlayerId).Initiative);
	}

	private sealed record ReflectionSample(
		string SampleId,
		int RetryCount);

	private sealed record ReflectionTarget(
		string SampleId,
		int RetryCount);
}
