using GrimSpace.Core.Engine;
using GrimSpace.Battle.Encounter.Generation;
using GrimSpace.Math;
using GrimSpace.Math.Grid;
using GrimSpace.Tests.Run;
using GrimSpace.Tutorials;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Areas;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Encounter;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Tests.World.StarSystem;
using GrimSpace.Tests.World.StarSystem.Traffic;
using BattleUnitType = GrimSpace.Units.Enums.EType;
using GrimSpace.Units.Enums;
using FleetType = GrimSpace.World.StarSystem.Units.EType;

namespace GrimSpace.Tests.World.StarSystem.Contracts;

[StarSystemTestSuite]
public sealed class HuntProvisioningTests(StarMapFixture maps)
{
	[Fact]
	public void OfferedContractsSpawnNothing()
	{
		var map = maps.FreshWithBeatAHunt(42);
		var initialCount = map.FleetRegistry.All.Count();

		Assert.Single(map.ContractRegistry.Pending);
		Assert.Equal(initialCount, map.FleetRegistry.All.Count());
	}

	[Fact]
	public void AcceptSingleHuntSpawnsPirateFleet()
	{
		var (engine, unitId, contractId) = CreateEngineAtIssuerDock(42);
		engine.Commit(ContractActionTestContext.Accept(engine.World, unitId, contractId));

		var spawned = engine.World.FleetRegistry.All
			.Single(unit => unit.State.Type == FleetType.PirateFleet);

		Assert.Equal(EFaction.Pirates, spawned.State.Faction);
		Assert.True(spawned.State.AtRest().Position != default);
		Assert.Null(engine.World.DockAt(spawned.State));
		Assert.Equal(24, spawned.State.PatrolRadius);
		Assert.Equal(3, spawned.State.SpeedPerTick);
		Assert.Equal(
			[BattleUnitType.RepurposedMiner, BattleUnitType.Buzz],
			spawned.Registrations.Select(declaration => declaration.Chassis));
		Assert.Equal(
			spawned.Members.Count,
			spawned.Members.Select(member => member.Id).Distinct(StringComparer.Ordinal).Count());

		using var run = RunTestKit.CreateFighterSupportRun();
		var playerFleet = run.StarSystem.Map.FleetRegistry.FleetOf(GrimSpace.Run.State.PlayerFleetUnitId);
		foreach (var declaration in spawned.Registrations)
			run.ItemInventory.Register(declaration, spawned.State.Id);
		var spawns = DeploymentPlacement.ForEngagement(
			[playerFleet, spawned],
			run.ItemInventory,
			seed: 7,
			gridSize: 20,
			playerFleet.State.Id,
			tutorialScriptedSpawn: true);
		var target = Assert.Single(spawns, spawn => spawn.Position == new Coord(8, 10, 10));
		Assert.Equal(BattleUnitType.RepurposedMiner, target.Ship.Spec.Chassis);
		var buzz = Assert.Single(spawns, spawn => spawn.Ship.Spec.Chassis == BattleUnitType.Buzz);
		Assert.Equal(new Coord(19, 11, 4), buzz.Position);
	}

	[Fact]
	public void PreviewReevaluationAndCommitPreserveFleetMemberIds()
	{
		var (engine, unitId, contractId) = CreateEngineAtIssuerDock(42);
		var action = ContractActionTestContext.Accept(engine.World, unitId, contractId);
		var sim = engine.CreateSimulation();

		Assert.True(sim.TryEnqueue(action));
		var previewIds = PirateMemberIds(sim.World);

		sim.Reevaluate();
		Assert.Equal(previewIds, PirateMemberIds(sim.World));

		engine.Commit(action);
		Assert.Equal(previewIds, PirateMemberIds(engine.World));
	}

	[Fact]
	public void AcceptHunt_UsesCompositionDeclaredBySpawnSpec()
	{
		var map = maps.FreshWithBeatAHunt(42);
		var searchArea = CreateSyntheticSearchArea(map, 1);
		var spawnSpec = new FleetSpawnSpec(
			FleetType.PirateFleet,
			EFaction.Pirates,
			7,
			[
				(BattleUnitType.Carrier, EShipGearTier.T0),
				(BattleUnitType.Fighter, EShipGearTier.T0),
			]);
		var objective = new HuntObjective(
			[new SpawnEncounterGroup("mixed-fleet", searchArea, 1, spawnSpec)]);
		RegisterSyntheticContract(map, "mixed-hunt", objective);

		var unitId = map.FleetRegistry.Ids.First();
		DockAtIssuer(map, unitId);
		var engine = CreateEngine(map, unitId);
		engine.Commit(ContractActionTestContext.Accept(engine.World, unitId, "mixed-hunt"));

		var fleet = engine.World.FleetRegistry.All
			.Single(unit => unit.State.Id.Contains("mixed-fleet", StringComparison.Ordinal));
		Assert.Equal(
			[BattleUnitType.Carrier, BattleUnitType.Fighter],
			fleet.Registrations.Select(declaration => declaration.Chassis));
	}

	[Fact]
	public void AcceptMultiGroupMultiCount_ProvisionsExpectedFleetTotal()
	{
		var map = maps.FreshWithBeatAHunt(42);
		var searchAreaAlpha = CreateSyntheticSearchArea(map, 2);
		var searchAreaBeta = CreateSyntheticSearchArea(map, 1);
		var objective = new HuntObjective(
		[
			new SpawnEncounterGroup("alpha", searchAreaAlpha, 2, CreateSpawnSpec(map.Seed, "alpha")),
			new SpawnEncounterGroup("beta", searchAreaBeta, 1, CreateSpawnSpec(map.Seed, "beta")),
		]);
		RegisterSyntheticContract(map, "multi-hunt", objective);

		var unitId = map.FleetRegistry.Ids.First();
		DockAtIssuer(map, unitId);
		var engine = CreateEngine(map, unitId);
		engine.Commit(ContractActionTestContext.Accept(engine.World, unitId, "multi-hunt"));

		var pirateFleets = engine.World.FleetRegistry.All
			.Where(unit => unit.State.Type == FleetType.PirateFleet)
			.ToList();
		Assert.Equal(3, pirateFleets.Count);
		Assert.Equal(2, pirateFleets.Count(unit => unit.State.Id.Contains("alpha", StringComparison.Ordinal)));
		Assert.Single(pirateFleets, unit => unit.State.Id.Contains("beta", StringComparison.Ordinal));
	}

	[Fact]
	public void ProvisioningDeterministic_PlanIsStableForSameInputs()
	{
		var map = maps.FreshWithBeatAHunt(42);
		var contract = map.ContractRegistry.Pending.First();
		var hunt = (HuntObjective)contract.Objective;

		var first = ContractFleetPlacement.Plan(
			hunt.SpawnGroups,
			contract.Id,
			map,
			map.FleetRegistry);
		var second = ContractFleetPlacement.Plan(
			hunt.SpawnGroups,
			contract.Id,
			map,
			map.FleetRegistry);

		Assert.Equal(
			first.Select(spawn => (spawn.UnitId, spawn.Coord.X, spawn.Coord.Z)).ToList(),
			second.Select(spawn => (spawn.UnitId, spawn.Coord.X, spawn.Coord.Z)).ToList());
	}

	[Fact]
	public void ProvisioningDeterministic_ForkPreservesPlannedProvisioning()
	{
		var (engine, unitId, contractId) = CreateEngineAtIssuerDock(42);
		engine.Commit(ContractActionTestContext.Accept(engine.World, unitId, contractId));
		var fork = engine.World.Fork();

		var original = CaptureProvisioning(engine.World);
		var forked = CaptureProvisioning(fork);
		Assert.Equal(original, forked);
	}

	[Fact]
	public void AcceptedSpawnIdsMatchObjectiveGroups()
	{
		var (engine, unitId, contractId) = CreateEngineAtIssuerDock(42);
		engine.Commit(ContractActionTestContext.Accept(engine.World, unitId, contractId));

		var contract = engine.World.ContractRegistry.All.First(c => c.Id == contractId);
		var hunt = (HuntObjective)contract.Objective;
		Assert.True(engine.World.ContractRegistry.TryGetState(contractId, out _));

		foreach (var group in hunt.SpawnGroups)
		{
			for (var index = 0; index < group.RequiredCount; index++)
			{
				var spawnUnitId = $"{contractId}.{group.GroupId}.{index}";
				Assert.True(engine.World.FleetRegistry.Contains(spawnUnitId));
			}
		}
	}

	[Fact]
	public void DuplicateUnitIdFailsBeforeMutation()
	{
		var map = maps.FreshWithBeatAHunt(42);
		var unitId = map.FleetRegistry.Ids.First();
		DockAtIssuer(map, unitId);

		var contract = map.ContractRegistry.Pending.First();
		var groupId = ((HuntObjective)contract.Objective).SpawnGroups[0].GroupId;
		var existingId = $"{contract.Id}.{groupId}.0";
		map.FleetRegistry.Add(StarSystemTestHarness.CreatePirateFleet(
			existingId,
			new Coord(10, 0, 10),
			EFaction.Pirates));

		var engine = CreateEngine(map, unitId);
		Assert.Throws<InvalidOperationException>(() =>
			engine.Commit(ContractActionTestContext.Accept(engine.World, unitId, contract.Id)));
		Assert.True(map.ContractRegistry.IsPending(contract.Id));
		Assert.Equal(1, map.FleetRegistry.All.Count(unit => unit.State.Type == FleetType.PirateFleet));
	}

	[Fact]
	public void PreviewDequeueUndoesSpawnsAndActivation()
	{
		var (engine, unitId, contractId) = CreateEngineAtIssuerDock(42);
		var initialCount = engine.World.FleetRegistry.All.Count();
		var sim = engine.CreateSimulation();

		Assert.True(sim.TryEnqueue(ContractActionTestContext.Accept(engine.World, unitId, contractId)));
		Assert.Equal(initialCount + 1, sim.World.FleetRegistry.All.Count());
		Assert.False(sim.World.ContractRegistry.IsPending(contractId));

		sim.Dequeue();

		Assert.Equal(initialCount, sim.World.FleetRegistry.All.Count());
		Assert.True(sim.World.ContractRegistry.IsPending(contractId));
		Assert.False(sim.World.ContractRegistry.TryGetState(contractId, out _));
	}

	[Fact]
	public void PirateAggressionRating_IsDeterministicForSameSpawnIdentity()
	{
		var spec = new FleetSpawnSpec(
			FleetType.PirateFleet,
			EFaction.Pirates,
			42,
			[(BattleUnitType.RepurposedMiner, EShipGearTier.T0)]);

		var first = ContractEnemySpawner.CreateAmbushFleet(
			spec,
			new Coord(1, 0, 1),
			"pirate-one",
			"member-one");
		var second = ContractEnemySpawner.CreateAmbushFleet(
			spec,
			new Coord(1, 0, 1),
			"pirate-one",
			"member-two");

		Assert.Equal(first.State.AggressionRating, second.State.AggressionRating);
		Assert.InRange(first.State.AggressionRating, 0, 10);
		var expected = new StableRandom(
			StableSeedMixer.From(spec.Seed)
				.Add("pirate-one")
				.Add("fleet-aggression")
				.Value)
			.TriangularWeightedNumber(0, 10);
		Assert.Equal(expected, first.State.AggressionRating);
	}

	[Fact]
	public void PirateAggressionRatingOverride_IsUsed()
	{
		var spec = new FleetSpawnSpec(
			FleetType.PirateFleet,
			EFaction.Pirates,
			42,
			[(BattleUnitType.RepurposedMiner, EShipGearTier.T0)],
			AggressionRatingOverride: 3);

		var fleet = ContractEnemySpawner.CreateAmbushFleet(
			spec,
			new Coord(1, 0, 1),
			"pirate",
			"member");

		Assert.Equal(3, fleet.State.AggressionRating);
	}

	private static IReadOnlyList<(string UnitId, int X, int Z)> CaptureProvisioning(StarMap map) =>
		map.FleetRegistry.All
			.Where(unit => unit.State.Type == FleetType.PirateFleet)
			.OrderBy(unit => unit.State.Id, StringComparer.Ordinal)
			.Select(unit => (
				unit.State.Id,
				unit.State.AtRest().Position.X,
				unit.State.AtRest().Position.Z))
			.ToList();

	private static string[] PirateMemberIds(StarMap map) =>
		map.FleetRegistry.All
			.Where(fleet => fleet.State.Type == FleetType.PirateFleet)
			.SelectMany(fleet => fleet.Members)
			.Select(member => member.Id)
			.OrderBy(id => id, StringComparer.Ordinal)
			.ToArray();

	private static void RegisterSyntheticContract(StarMap map, string contractId, HuntObjective objective)
	{
		var contract = new Contract(
			contractId,
			objective,
			EDangerLevel.VeryLow,
			map.ControllingFaction,
			new ContractTerms(ResourceBundle.Of(ResourceId.Credits, TutorialBeatContracts.BeatAHuntRewardCredits)),
			ContractNarrative.ForHunt("Synthetic Hunt"));
		Assert.True(map.ContractRegistry.TryAdd(contract));
	}

	private static AreaPick CreateSyntheticSearchArea(StarMap map, int spawnCount)
	{
		var center = new Coord(map.Width / 2, 0, map.Height / 2);
		var plan = map.Blueprint.SupplyPlan;
		var spawnPoints = Enumerable.Range(0, spawnCount)
			.Select(index => center + new Coord(index, 0, 0))
			.ToArray();
		return new AreaPick(
			new AreaIntel(
				"Somewhere in the area between {A} and {B}.",
				plan.RefineryPoiId,
				plan.StoragePoiId,
				plan.ExtractionPoiId),
			spawnPoints);
	}

	private static FleetSpawnSpec CreateSpawnSpec(int mapSeed, string groupId) =>
		new(
			FleetType.PirateFleet,
			EFaction.Pirates,
			unchecked((int)GrimSpace.Math.StableSeedMixer.From(mapSeed).Add(groupId).Value),
			[(BattleUnitType.RepurposedMiner, EShipGearTier.T0)]);

	private static void DockAtIssuer(StarMap map, string unitId)
	{
		var issuerDockId = map.DocksByPoiId[map.Blueprint.SupplyPlan.AdministrativePoiId].Id;
		var state = map.FleetRegistry.FleetOf(unitId).State;
		state.Travel = new FleetTravel.AtRest(map.DocksById[issuerDockId].Position);
	}

	private static Engine<StarMap, ActorRuntime> CreateEngine(StarMap map, string unitId)
	{
		var runtimes = new ActorRuntimes<ActorRuntime>();
		runtimes.For(unitId);
		return new Engine<StarMap, ActorRuntime>(map, runtimes);
	}

	private (Engine<StarMap, ActorRuntime> engine, string unitId, string contractId) CreateEngineAtIssuerDock(
		int seed = 42)
	{
		var map = maps.FreshWithBeatAHunt(seed);
		var unitId = map.FleetRegistry.Ids.First();
		DockAtIssuer(map, unitId);
		var engine = CreateEngine(map, unitId);
		var contractId = map.ContractRegistry.Pending.First().Id;
		return (engine, unitId, contractId);
	}
}
