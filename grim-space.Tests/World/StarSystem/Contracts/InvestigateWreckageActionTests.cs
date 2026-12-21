using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using RunState = GrimSpace.Run.State;
using GrimSpace.Units.Enums;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Areas;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Encounter;
using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;
using GrimSpace.Tests.World.StarSystem.Traffic;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Tests;
using BattleUnitType = GrimSpace.Units.Enums.EType;
using FleetType = GrimSpace.World.StarSystem.Units.EType;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.World.StarSystem.PilotCapabilities;

namespace GrimSpace.Tests.World.StarSystem.Contracts;

[StarSystemTestSuite]
public sealed class InvestigateWreckageActionTests(StarMapFixture maps)
{
	private const int RewardCredits = 75;
	private const int SalvageScrap = 4;

	[Fact]
	public void InvestigateSalvage_GrantsSalvageAndCompletionPaymentSeparately()
	{
		var (engine, unitId, contractId) = CreateEngine(new WreckageOutcome.Salvage(
			ResourceBundle.Of(ResourceId.ScrapAlloy, SalvageScrap)));
		OpenWreckDecision(engine, unitId, contractId);

		engine.Commit(new InvestigateWreckageAction(unitId, contractId));

		Assert.True(ContractFactory.IsWreckageObjectiveMet(contractId, engine.World, unitId));
		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy + SalvageScrap,
			engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));

		ContractActionTestContext.ReevaluateAndComplete(engine, unitId);

		Assert.True(engine.World.ContractRegistry.IsCompleted(contractId));
		Assert.Equal(
			StrategicEconomyConfig.StartingCredits + RewardCredits,
			engine.World.PlayerResources.GetBalance(ResourceId.Credits));
		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy + SalvageScrap,
			engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
	}

	[Fact]
	public void InvestigateSalvage_AppliesStackedPilotScrapBonus()
	{
		var (engine, unitId, contractId) = CreateEngine(
			new WreckageOutcome.Salvage(
				ResourceBundle.Of(ResourceId.ScrapAlloy, SalvageScrap)),
			strategicGrants: StackGrants(EPilotCapabilityId.ScrapRewardBonus, 2));
		OpenWreckDecision(engine, unitId, contractId);

		engine.Commit(new InvestigateWreckageAction(unitId, contractId));

		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy + 5,
			engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
	}

	[Fact]
	public void OptimalityContractPayment_AppliesCreditBonusButNotToSalvage()
	{
		var (engine, unitId, contractId) = CreateEngine(
			new WreckageOutcome.Salvage(
				ResourceBundle.Of(ResourceId.ScrapAlloy, SalvageScrap)),
			strategicGrants: StackGrants(EPilotCapabilityId.OptimalityContractCreditBonus, 1),
			issuer: EFaction.TheOptimality);
		OpenWreckDecision(engine, unitId, contractId);

		engine.Commit(new InvestigateWreckageAction(unitId, contractId));
		ContractActionTestContext.ReevaluateAndComplete(engine, unitId);

		Assert.True(engine.World.ContractRegistry.IsCompleted(contractId));
		Assert.Equal(
			StrategicEconomyConfig.StartingCredits + 79,
			engine.World.PlayerResources.GetBalance(ResourceId.Credits));
		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy + SalvageScrap,
			engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
	}

	[Fact]
	public void ScrapBonusDoesNotApplyToContractPayment()
	{
		var (engine, unitId, contractId) = CreateEngine(
			new WreckageOutcome.Salvage(ResourceBundle.Empty),
			strategicGrants: StackGrants(EPilotCapabilityId.ScrapRewardBonus, 1));
		OpenWreckDecision(engine, unitId, contractId);

		engine.Commit(new InvestigateWreckageAction(unitId, contractId));
		ContractActionTestContext.ReevaluateAndComplete(engine, unitId);

		Assert.Equal(
			StrategicEconomyConfig.StartingCredits + RewardCredits,
			engine.World.PlayerResources.GetBalance(ResourceId.Credits));
	}

	[Fact]
	public void InvestigateSalvage_PreservesUnrelatedResources()
	{
		var (engine, unitId, contractId) = CreateEngine(
			new WreckageOutcome.Salvage(ResourceBundle.Create(
				(ResourceId.ScrapAlloy, SalvageScrap),
				(ResourceId.IndustrialCore, 2))),
			strategicGrants: StackGrants(EPilotCapabilityId.ScrapRewardBonus, 1));
		OpenWreckDecision(engine, unitId, contractId);

		engine.Commit(new InvestigateWreckageAction(unitId, contractId));

		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy + 5,
			engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		Assert.Equal(2, engine.World.PlayerResources.GetBalance(ResourceId.IndustrialCore));
	}

	[Fact]
	public void InvestigateSalvage_SimulationMatchesCommitAndDequeueUndoes()
	{
		var (engine, unitId, contractId) = CreateEngine(
			new WreckageOutcome.Salvage(
				ResourceBundle.Of(ResourceId.ScrapAlloy, SalvageScrap)),
			strategicGrants: StackGrants(EPilotCapabilityId.ScrapRewardBonus, 1));
		OpenWreckDecision(engine, unitId, contractId);
		var action = new InvestigateWreckageAction(unitId, contractId);
		var simulation = engine.CreateSimulation();

		Assert.True(simulation.TryEnqueue(action));
		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy + 5,
			simulation.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
		simulation.Dequeue();
		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy,
			simulation.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));

		engine.Commit(action);
		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy + 5,
			engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
	}

	[Fact]
	public void ReachAmbush_SpawnsFleetIntoEngagementDecision()
	{
		var ambushSpec = new FleetSpawnSpec(FleetType.PirateFleet, EFaction.Pirates, 9, [(BattleUnitType.RepurposedMiner, EShipGearTier.T0)]);
		var (engine, unitId, contractId) = CreateEngine(new WreckageOutcome.Ambush(ambushSpec));
		var ambushUnitId = $"{contractId}.wreckage.ambush";
		PlaceHolderAtWreck(engine, unitId, contractId);

		engine.Commit([new ReachWreckageAction(unitId, contractId, "ambush-test")]);

		Assert.True(engine.World.FleetRegistry.Contains(ambushUnitId));
		Assert.False(WreckageQueries.TryGetPendingPlayerWreckDecision(engine.World, unitId, out _));
		Assert.True(EngagementQueries.TryGetPendingPlayerEngagement(engine.World, unitId, out var pending));
		Assert.True(pending.FleeFailsAmbush);
		Assert.True(pending.AllowsReinforcements);
		Assert.Equal(0, pending.HazardPayCredits);
		Assert.Equal(0, pending.FleeFuelCost);
		Assert.False(InvestigateWreckageDef.Instance.IsLegal(
			new InvestigateWreckageAction(unitId, contractId), engine.World, engine.ActorRuntimes.For(unitId)));

		var history = engine.Commit(new EngageAction(unitId));

		Assert.True(EngagementQueries.TryGetCommittedPlayerEngagement(engine.World, unitId, out var committed));
		Assert.True(committed.AllowsReinforcements);
		Assert.Contains(
			history,
			entry => entry is Record<EngagementCommitted>);
		Assert.DoesNotContain(history, entry => entry is Record<HazardPayrollResult>);
		Assert.False(ContractFactory.IsWreckageObjectiveMet(contractId, engine.World, unitId));
		ContractActionTestContext.ReevaluateAndComplete(engine, unitId);
		Assert.False(engine.World.ContractRegistry.IsCompleted(contractId));

		var outcome = AmbushVictory(engine.World, unitId, ambushUnitId);
		engine.Commit(new ResolveEngagementAction(unitId, outcome, [], ResourceBundle.Empty));
		ContractActionTestContext.ReevaluateAndComplete(engine, unitId);

		Assert.True(ContractFactory.IsWreckageObjectiveMet(contractId, engine.World, unitId));
		Assert.True(engine.World.ContractRegistry.IsCompleted(contractId));
		Assert.Equal(
			StrategicEconomyConfig.StartingScrapAlloy,
			engine.World.PlayerResources.GetBalance(ResourceId.ScrapAlloy));
	}

	[Fact]
	public void FleeAmbush_FailsContractForFreeAndRemovesFleet()
	{
		var ambushSpec = new FleetSpawnSpec(FleetType.PirateFleet, EFaction.Pirates, 9, [(BattleUnitType.RepurposedMiner, EShipGearTier.T0)]);
		var (engine, unitId, contractId) = CreateEngine(new WreckageOutcome.Ambush(ambushSpec));
		var ambushUnitId = $"{contractId}.wreckage.ambush";
		PlaceHolderAtWreck(engine, unitId, contractId);
		engine.Commit([new ReachWreckageAction(unitId, contractId, "ambush-test")]);
		var fuel = engine.World.PlayerResources.GetBalance(ResourceId.Fuel);

		engine.Commit(new FleeAction(unitId));

		Assert.Equal(fuel, engine.World.PlayerResources.GetBalance(ResourceId.Fuel));
		Assert.True(engine.World.ContractRegistry.TryGetState(contractId, out var state)
			&& state.Status == EContractStatus.Failed);
		Assert.False(engine.World.FleetRegistry.Contains(ambushUnitId));
		Assert.False(EngagementQueries.TryGetPendingPlayerEngagement(engine.World, unitId, out _));
		Assert.False(engine.World.WaitingForPlayerInput);
	}

	[Fact]
	public void Investigate_WhenAlreadyInvestigated_IsIllegal()
	{
		var (engine, unitId, contractId) = CreateEngine(new WreckageOutcome.Salvage(ResourceBundle.Empty));
		OpenWreckDecision(engine, unitId, contractId);
		engine.Commit(new InvestigateWreckageAction(unitId, contractId));

		var runtime = engine.ActorRuntimes.For(unitId);
		Assert.False(InvestigateWreckageDef.Instance.IsLegal(
			new InvestigateWreckageAction(unitId, contractId),
			engine.World,
			runtime));
	}

	[Fact]
	public void Investigate_WithoutPendingDecision_IsIllegal()
	{
		var (engine, unitId, contractId) = CreateEngine(new WreckageOutcome.Salvage(ResourceBundle.Empty));
		PlaceHolderAtWreck(engine, unitId, contractId);

		var sim = engine.CreateSimulation();
		Assert.False(sim.TryEnqueue(new InvestigateWreckageAction(unitId, contractId)));
	}

	private (Engine<StarMap, ActorRuntime> Engine, string UnitId, string ContractId) CreateEngine(
		WreckageOutcome outcome,
		IReadOnlyList<PilotCapabilityGrant>? strategicGrants = null,
		EFaction? issuer = null,
		int seed = 42)
	{
		var map = maps.Fresh(seed);
		StarSystemTestHarness.AddPlayerFleet(map, RunState.PlayerFleetUnitId);
		var contract = RegisterWreckageContract(
			map,
			"contract-wreckage-test",
			outcome,
			issuer ?? map.ControllingFaction);

		var runtimes = new ActorRuntimes<ActorRuntime>();
		if (strategicGrants is not null)
			runtimes.For(RunState.PlayerFleetUnitId).ReplaceStrategicCapabilities(strategicGrants);
		var engine = new Engine<StarMap, ActorRuntime>(map, runtimes, rules: StarMapPilotCapabilities.Rules);
		return (engine, RunState.PlayerFleetUnitId, contract.Id);
	}

	private static void OpenWreckDecision(Engine<StarMap, ActorRuntime> engine, string unitId, string contractId)
	{
		PlaceHolderAtWreck(engine, unitId, contractId);
		engine.Commit([new ReachWreckageAction(unitId, contractId)]);
	}

	private static void PlaceHolderAtWreck(Engine<StarMap, ActorRuntime> engine, string unitId, string contractId)
	{
		engine.Commit(ContractActionTestContext.Accept(engine.World, unitId, contractId));
		var wreck = (WreckageObjective)engine.World.ContractRegistry.All
			.First(contract => contract.Id == contractId)
			.Objective;
		UpdateLocationEffect.StopAt(unitId, wreck.Position)
			.Apply(engine.World, engine.ActorRuntimes.For(unitId), unitId);
	}

	private static BattleOutcome AmbushVictory(StarMap map, string playerId, string ambushUnitId)
	{
		var battleId = map.StateOf(playerId).CurrentEngagement!.Id;
		return new BattleOutcome(
			battleId,
			EBattleResult.Win,
			[..map.FleetRegistry.All.SelectMany(fleet =>
				fleet.Members.Select(member => OutcomeTestKit.Handoff(
					member.Id,
					OutcomeTestKit.ChassisFromShipId(member.Id),
					fleet.State.Id == ambushUnitId ? 0 : 1)))]);
	}

	private static Contract RegisterWreckageContract(
		StarMap map,
		string contractId,
		WreckageOutcome outcome,
		EFaction issuer)
	{
		var center = new Coord(map.Width / 2, 0, map.Height / 2);
		var searchArea = new AreaPick(
			new AreaIntel(
				"Somewhere near {A}.",
				ContractActionTestContext.AdministrativePoiId,
				ContractActionTestContext.AdministrativePoiId,
				ContractActionTestContext.AdministrativePoiId),
			[center]);
		var contract = new Contract(
			contractId,
			new WreckageObjective($"{contractId}.wreckage", searchArea, outcome),
			EDangerLevel.VeryLow,
			issuer,
			new ContractTerms(ResourceBundle.Of(ResourceId.Credits, RewardCredits)),
			new ContractNarrative("Test Wreck", "Investigate the debris."));
		Assert.True(map.ContractRegistry.TryAdd(contract));
		return contract;
	}

	private static IReadOnlyList<PilotCapabilityGrant> StackGrants(
		EPilotCapabilityId capabilityId,
		int stacks)
	{
		var grants = new PilotCapabilityGrant[stacks];
		for (var index = 0; index < stacks; index++)
		{
			grants[index] = new PilotCapabilityGrant(
				capabilityId,
				$"pilot-{index}",
				new PilotCapabilitySource(EPilotCapabilitySourceKind.Skill, "test-skill"));
		}
		return grants;
	}
}
