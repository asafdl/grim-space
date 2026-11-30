using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Ai;

[BattleTestSuite]
public sealed class EnemyLightningCannonScoringTests
{
	[Fact]
	public async Task BuildTurnActions_FiresLightningCannonWhenAlignedWithPlayer()
	{
		var playerPos = new Coord(3, 5, 5);
		var enemyPos = new Coord(8, 5, 5);
		var player = CreateUnit(ETeam.Player, "player", playerPos, EType.Fighter, new Coord(1, 0, 0), Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", enemyPos, EType.Carrier, new Coord(-1, 0, 0), Coord.Up);
		enemy.State.CurrentActionPoints = 0;

		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.Contains(actions, action => action is LightningCannonAction);
	}

	[Fact]
	public async Task BuildTurnActions_FiresStingAtPlayerBehindBuzz()
	{
		var player = CreateUnit(ETeam.Player, "player", new Coord(5, 5, 5), EType.Fighter, Coord.Forward, Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", new Coord(8, 5, 5), EType.Buzz, new Coord(1, 0, 0), Coord.Up);
		enemy.State.CurrentActionPoints = 0;
		enemy.State.CurrentManeuverPoints = 0;
		using var battle = BattleTestFixture.BeginSimulation(player, enemy);

		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.Single(actions.OfType<StingAction>());
	}

	[Fact]
	public async Task BuildTurnActions_TurnsToFireSting()
	{
		var player = CreateUnit(ETeam.Player, "player", new Coord(5, 5, 5), EType.Fighter, Coord.Forward, Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", new Coord(8, 5, 5), EType.Buzz, Coord.Forward, Coord.Up);
		enemy.State.CurrentActionPoints = 0;
		using var battle = BattleTestFixture.BeginSimulation(player, enemy);

		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.Contains(actions, action => action is HeadingTurnAction);
		Assert.Single(actions.OfType<StingAction>());
	}

	[Fact]
	public async Task BuildTurnActions_DoesNotFireStingAtBlockedPlayer()
	{
		var player = CreateUnit(ETeam.Player, "player", new Coord(5, 5, 5), EType.Fighter, Coord.Forward, Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", new Coord(8, 5, 5), EType.Buzz, new Coord(1, 0, 0), Coord.Up);
		enemy.State.CurrentActionPoints = 0;
		enemy.State.CurrentManeuverPoints = 0;
		using var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", new Coord(7, 5, 5), grid, [new Coord(7, 5, 5)]));

		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.DoesNotContain(actions, action => action is StingAction);
	}

	[Fact]
	public void StingEngagementPrefersRearFacingTheDistantOpponent()
	{
		var player = CreateUnit(ETeam.Player, "player", new Coord(3, 5, 5), EType.Fighter, Coord.Forward, Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", new Coord(8, 5, 5), EType.Buzz, new Coord(1, 0, 0), Coord.Up);
		enemy.State.CurrentActionPoints = 0;
		using var rearBattle = BattleTestFixture.BeginSimulation(player, enemy);
		var rear = (BattleSimulation)rearBattle.Engine.CreateSimulation();
		enemy.State.Fore = new Coord(-1, 0, 0);
		using var frontBattle = BattleTestFixture.BeginSimulation(player, enemy);
		var front = (BattleSimulation)frontBattle.Engine.CreateSimulation();

		Assert.True(EnemySearchInput.Evaluate(rear, rear, "enemy").Score
			> EnemySearchInput.Evaluate(front, front, "enemy").Score);
	}

	[Fact]
	public void StingThreatStopsAtFirstShip()
	{
		var buzz = CreateUnit(ETeam.Player, "buzz", new Coord(5, 5, 5), EType.Buzz, new Coord(-1, 0, 0), Coord.Up);
		var first = CreateUnit(ETeam.Enemy, "first", new Coord(6, 5, 5), EType.Fighter, Coord.Forward, Coord.Up);
		var behind = CreateUnit(ETeam.Enemy, "behind", new Coord(7, 5, 5), EType.Fighter, Coord.Forward, Coord.Up);
		using var battle = BattleTestFixture.BeginSimulation(buzz, [first, behind]);
		var world = battle.Engine.World;

		Assert.Equal(1, EnemySearchInput.CountThreatsAgainst(world, "first", "first"));
		Assert.Equal(0, EnemySearchInput.CountThreatsAgainst(world, "behind", "behind"));
	}

	[Fact]
	public async Task BuildTurnActions_TurnsAndFiresWhenTranslationApIsExhausted()
	{
		var playerPos = new Coord(3, 5, 5);
		var enemyPos = new Coord(8, 5, 5);
		var player = CreateUnit(ETeam.Player, "player", playerPos, EType.Fighter, Coord.Forward, Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", enemyPos, EType.Carrier, Coord.Forward, Coord.Up);
		enemy.State.CurrentActionPoints = 0;

		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.Contains(actions, action => action is HeadingTurnAction);
		Assert.Contains(actions, action => action is LightningCannonAction);
	}

	[Fact]
	public async Task BuildTurnActions_TurnsTowardPlayerWhenParallelAndCannotShoot()
	{
		var playerPos = new Coord(3, 5, 5);
		var enemyPos = new Coord(8, 5, 5);
		var player = CreateUnit(ETeam.Player, "player", playerPos, EType.Fighter, Coord.Forward, Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", enemyPos, EType.Carrier, Coord.Forward, Coord.Up);

		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.Contains(actions, action => action is HeadingTurnAction);
	}

	[Fact]
	public async Task BuildTurnActions_TurnsToFireLightningCannonWhenShotNeedsAlignment()
	{
		var playerPos = new Coord(3, 5, 5);
		var enemyPos = new Coord(8, 5, 5);
		var player = CreateUnit(ETeam.Player, "player", playerPos, EType.Fighter, new Coord(1, 0, 0), Coord.Up);
		var enemy = CreateUnit(
			ETeam.Enemy,
			"enemy",
			enemyPos,
			EType.Carrier,
			new Coord(0, 0, 1),
			Coord.Up);

		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.Contains(actions, action => action is HeadingTurnAction);
		Assert.Contains(actions, action => action is LightningCannonAction);
	}

	[Fact]
	public async Task BuildTurnActions_DoesNotFireWhenLineFullyBlocked()
	{
		var playerPos = new Coord(3, 5, 5);
		var enemyPos = new Coord(8, 5, 5);
		var player = CreateUnit(ETeam.Player, "player", playerPos, EType.Fighter, new Coord(1, 0, 0), Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", enemyPos, EType.Carrier, new Coord(-1, 0, 0), Coord.Up);
		enemy.State.CurrentActionPoints = 0;

		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", new Coord(5, 5, 5), grid, [new Coord(5, 5, 5)]));
		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.DoesNotContain(actions, action => action is LightningCannonAction);
	}

	[Fact]
	public async Task BuildTurnActions_OffAxisAsteroidDoesNotSuppressAttack()
	{
		var playerPos = new Coord(3, 5, 5);
		var enemyPos = new Coord(8, 5, 5);
		var player = CreateUnit(ETeam.Player, "player", playerPos, EType.Fighter, new Coord(1, 0, 0), Coord.Up);
		var enemy = CreateUnit(ETeam.Enemy, "enemy", enemyPos, EType.Carrier, new Coord(-1, 0, 0), Coord.Up);
		enemy.State.CurrentActionPoints = 0;

		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var grid = battle.Engine.World.Grid;
		BattleTestWorld.InjectNonUnit(
			battle.Engine.World,
			Asteroid.Create("asteroid", new Coord(5, 6, 5), grid, [new Coord(5, 6, 5)]));
		var actions = await BattleTestFixture.AwaitUnitActions(battle, enemy);

		Assert.Contains(actions, action => action is LightningCannonAction);
	}

	private static Unit CreateUnit(
		ETeam team,
		string id,
		Coord position,
		EType type,
		Coord fore,
		Coord dorsal) =>
		Factory.Create(
			ShipInstance.FromCatalog(id, type),
			team,
			position,
			new AiController(),
			fore,
			dorsal);
}
