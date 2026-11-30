using System.Collections.Frozen;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class StingActionTests
{
	private static readonly Coord Origin = new(5, 5, 5);
	private static readonly StingAction Sting = new("player", ESpatialOrientation.Retro);

	[Theory]
	[InlineData(0, 40, 0)]
	[InlineData(30, 10, 0)]
	[InlineData(100, 0, 40)]
	public void StingDamagesShieldsAndHullAndCanBeUndone(int shields, int hullDamage, int shieldRemaining)
	{
		var target = BattleTestFixture.Enemy(Origin - Coord.Forward * 3);
		var face = BodyFrame.From(target.State).HitFaceFrom(Origin);
		target.State.CurrentShieldPoints.Fill(0);
		target.State.CurrentShieldPoints[face] = shields;
		var sim = BattleTestFixture.BeginSimulation(Buzz(), target).PlayerAgent.Sim;

		Assert.True(sim.TryEnqueue(Sting));
		Assert.Equal(200 - hullDamage, sim.World.StateOf("enemy").CurrentHullPoints);
		Assert.Equal(shieldRemaining, sim.World.StateOf("enemy").CurrentShieldPoints[face]);
		Assert.False(sim.TryEnqueue(Sting));
		Assert.True(sim.TryUndoLast());
		Assert.Equal(200, sim.World.StateOf("enemy").CurrentHullPoints);
		Assert.Equal(shields, sim.World.StateOf("enemy").CurrentShieldPoints[face]);
	}

	[Fact]
	public void StingStopsAtFirstShipAndDoesNotReachBeyondThreeCells()
	{
		var near = BattleTestFixture.Enemy(Origin - Coord.Forward * 2);
		near.State.CurrentShieldPoints.Fill(0);
		var behind = Factory.Create(
			ShipInstance.FromCatalog("behind", EType.Fighter),
			ETeam.Enemy,
			Origin - Coord.Forward * 3,
			new AiController());
		behind.State.CurrentShieldPoints.Fill(0);
		var sim = BattleTestFixture.BeginSimulation(Buzz(), [near, behind]).PlayerAgent.Sim;

		Assert.True(sim.TryEnqueue(Sting));
		Assert.Equal(160, sim.World.StateOf("enemy").CurrentHullPoints);
		Assert.Equal(200, sim.World.StateOf("behind").CurrentHullPoints);

		var far = BattleTestFixture.Enemy(Origin - Coord.Forward * 4);
		far.State.CurrentShieldPoints.Fill(0);
		var farSim = BattleTestFixture.BeginSimulation(Buzz(), far).PlayerAgent.Sim;
		Assert.True(farSim.TryEnqueue(Sting));
		Assert.Equal(200, farSim.World.StateOf("enemy").CurrentHullPoints);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void StingStopsAtTerrainAndAbilityBlockers(bool goop)
	{
		var target = BattleTestFixture.Enemy(Origin - Coord.Forward * 3);
		var obstacle = Origin - Coord.Forward * 2;
		using var battle = BattleTestFixture.BeginSimulation(
			Buzz(), target, blocked: goop ? new HashSet<Coord>() : new HashSet<Coord> { obstacle });
		if (goop)
		{
			BattleTestWorld.InjectNonUnit(battle.Engine.World, new GoopHazard
			{
				Id = "goop",
				ActorId = "player",
				Center = obstacle,
				Frame = BodyFrame.WorldAligned(obstacle),
				Cells = new[] { obstacle }.ToFrozenSet(),
			});
		}
		var sim = battle.Engine.CreateSimulation();

		Assert.Equal(new[] { Origin - Coord.Forward }, StingDef.Instance.AffectedCells(Sting, sim.World));
		Assert.True(sim.TryEnqueue(Sting));
		Assert.Equal(200, sim.World.StateOf("enemy").CurrentHullPoints);
	}

	[Fact]
	public void StingStopsAtGridBoundary()
	{
		var buzz = Factory.Create(
			ShipInstance.FromCatalog("player", EType.Buzz),
			ETeam.Player, new Coord(5, 5, 1), new UserExecutionAgent());
		using var battle = BattleTestFixture.BeginSimulation(buzz, BattleTestFixture.Enemy(new Coord(8, 5, 5)));

		var cells = StingDef.Instance.AffectedCells(Sting, battle.Engine.World);

		Assert.Equal(new[] { new Coord(5, 5, 0) }, cells);
	}

	private static Unit Buzz() =>
		Factory.Create(
			ShipInstance.FromCatalog("player", EType.Buzz),
			ETeam.Player,
			Origin,
			new UserExecutionAgent());
}
