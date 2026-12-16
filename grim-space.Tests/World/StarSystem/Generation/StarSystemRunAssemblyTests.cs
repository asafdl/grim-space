using GrimSpace.Run;
using GrimSpace.Tests.World.StarSystem.Traffic;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Actions;
using GrimSpace.World.StarSystem.Generation;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Units;
using RunState = GrimSpace.Run.State;
using GrimSpace.Tests.World.StarSystem;

namespace GrimSpace.Tests.World.StarSystem.Generation;

[StarSystemTestSuite]
[IntegrationTestSuite]
public sealed class StarSystemRunAssemblyTests(StarMapFixture maps)
{
	[Theory]
	[InlineData(0)]
	[InlineData(7)]
	[InlineData(42)]
	public void CreateSession_AddsPlayerFleetInOpenSpaceNearTradeHub(int seed)
	{
		using var starSystem = StarSystemOrchestrator.CreateSession(RunState.PlayerFleetUnitId, seed);

		Assert.Equal(30, starSystem.Map.FleetRegistry.Ids.Count());
		var playerFleet = starSystem.Map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);
		Assert.Equal(EType.PlayerFleet, playerFleet.State.Type);
		var member = Assert.Single(playerFleet.Members);
		Assert.StartsWith("fighter-", member.Id);
		Assert.Empty(playerFleet.State.ChoreDockIds);
		var position = Assert.IsType<FleetTravel.AtRest>(playerFleet.State.Travel).Position;
		var dock = starSystem.Map.DocksByPoiId[SupplySystemPlan.Copper.TradeHubPoiId];
		var dx = position.X - dock.Position.X;
		var dz = position.Z - dock.Position.Z;
		Assert.InRange(dx * dx + dz * dz, 13 * 13, 100 * 100);
		Assert.Null(starSystem.Map.DockAt(playerFleet.State));
		Assert.True(starSystem.Map.PathfindingTerrain.IsTraversable(position));
		Assert.IsType<PathfindingResult.Found>(
			new GridPathfinder(starSystem.Map.PathfindingTerrain).FindPath(position, dock.Position));
	}

	[Fact]
	public void CreateNewRun_PlayerPartyAndWorldFleetShareMembers()
	{
		var run = RunState.CreateNewRun(42);
		var worldFleet = run.StarSystem.Map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);

		Assert.Equal(run.GetFieldedShipIds(), worldFleet.Members.Select(member => member.Id).ToArray());
	}

	[Fact]
	public void CreateNewRun_HasTwentyNineNpcUnitsOnly()
	{
		var map = maps.Fresh(42);

		Assert.Equal(29, map.FleetRegistry.Ids.Count());
		Assert.DoesNotContain(map.FleetRegistry.Ids, id => id == RunState.PlayerFleetUnitId);
		Assert.All(map.FleetRegistry.All, fleet => Assert.Empty(fleet.Members));
	}

	[Fact]
	public void CreateSession_SpawnsPlayerFleetDeterministically()
	{
		using var first = StarSystemOrchestrator.CreateSession(RunState.PlayerFleetUnitId, 7);
		using var second = StarSystemOrchestrator.CreateSession(RunState.PlayerFleetUnitId, 7);

		var firstFleet = first.Map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);
		var secondFleet = second.Map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);
		Assert.Equal(
			Assert.IsType<FleetTravel.AtRest>(firstFleet.State.Travel).Position,
			Assert.IsType<FleetTravel.AtRest>(secondFleet.State.Travel).Position);
		Assert.IsType<FleetTravel.AtRest>(secondFleet.State.Travel);
	}

	[Fact]
	public void Subscribe_ExposesCommittedEntries()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, RunState.PlayerFleetUnitId);
		using var starSystem = StarSystemOrchestrator.FromMap(map, RunState.PlayerFleetUnitId);
		ChangeResourcesAction? received = null;
		using var subscription = starSystem.Subscribe<ChangeResourcesAction>(
			action => received = action);
		var action = new ChangeResourcesAction(
			RunState.PlayerFleetUnitId,
			TransactionSource.DebugGrant,
			ResourceBundle.Create((ResourceId.Credits, 1)));

		starSystem.CommitSetup(action);

		Assert.Equal(action, received);
	}

	[Fact]
	public void AddPlayerFleet_AddsPlayerFleetAtTradeHub()
	{
		var map = maps.Fresh(42);
		StarSystemTestHarness.AddPlayerFleet(map, RunState.PlayerFleetUnitId);

		Assert.Equal(30, map.FleetRegistry.Ids.Count());
		var playerFleet = map.FleetRegistry.FleetOf(RunState.PlayerFleetUnitId);
		Assert.Equal(
			map.DocksByPoiId[SupplySystemPlan.Copper.TradeHubPoiId].Id,
			map.DockAt(playerFleet.State)!.Id);
	}
}
