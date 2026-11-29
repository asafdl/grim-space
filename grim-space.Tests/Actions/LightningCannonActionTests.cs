using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Units.Maneuvering;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.World;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Run.Items;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Specs;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class LightningCannonActionTests
{
	private const string PlayerId = "player";

	private static int TotalDurability(GrimSpace.Battle.Units.State state)
	{
		var total = state.CurrentHullPoints;
		foreach (var face in Enum.GetValues<ESpatialOrientation>())
			total += state.CurrentShieldPoints[face];
		return total;
	}

	[Fact]
	public void LightningCannonAppliesResolveImmediately()
	{
		var playerPos = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(
			playerPos, TurnOrchestrationTests.EnemyInLightningCannonLine(playerPos));
		var durabilityBefore = TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle)));

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));
		Assert.True(durabilityBefore > TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle))));
	}

	[Fact]
	public void CoreDamageIsAppliedBeforePilotDamage()
	{
		var playerPos = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(
			playerPos, TurnOrchestrationTests.EnemyInLightningCannonLine(playerPos));
		var ship = ShipInstance.FromCatalog(PlayerId, EType.Fighter);
		var mount = ship.Loadout.InstalledAbilities
			.Single(ability => ability.Kind == GrimSpace.Units.Loadouts.Abilities.EAbilityKind.LightningCannon).Mount;
		var core = new CoreItem(
			"weapon", ECoreKind.Weapon, 3,
			[
				new CoreModifier(ECoreModifierKind.AbilityDamageFlat, 50),
				new CoreModifier(ECoreModifierKind.AbilityDamagePercent, 20),
				new CoreModifier(ECoreModifierKind.WeaponDamagePercent, 20),
			], mount.Kind);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), core);
		var world = battle.PlayerAgent.Sim.World;
		world.StateOf(PlayerId).Loadout = ship.CreateCombatConfiguration().Loadout;
		world.StateOf(PlayerId).Statuses.Add(new OutgoingDamageBonus());
		var target = world.StateOf(BattleTestFixture.FirstEnemyId(battle));
		target.CurrentHullPoints = 1000;
		foreach (var face in Enum.GetValues<ESpatialOrientation>())
			target.CurrentShieldPoints[face] = 0;

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));

		Assert.Equal(615, battle.PlayerAgent.Sim.StateOf<ActorState>(target.Id).CurrentHullPoints);
	}

	[Fact]
	public void LightningCannonPossibleWhenBurstMissesOpponent()
	{
		var playerPos = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(playerPos, new Coord(0, 0, 0));
		var action = new LightningCannonAction(PlayerId);

		Assert.True(LightningCannonDef.Instance.IsPossible(action, battle.PlayerAgent.Sim.World, battle.PlayerAgent.Sim.RuntimeFor(PlayerId)));
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));
	}

	[Fact]
	public void ResolveTurnAppliesLightningCannonDamageToEnemyInBurst()
	{
		var playerPos = new Coord(5, 5, 5);
		var enemyPos = playerPos + Coord.Forward * 6;
		var battle = TurnOrchestrationTests.CreateOrchestrator(playerPos, enemyPos);
		var durabilityBefore = TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle)));
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));

		var replay = BattleTestActions.CommitAndResolve(battle);

		Assert.Contains(replay.Actions, action => action is LightningCannonAction);
		Assert.True(durabilityBefore > TotalDurability(battle.Engine.World.StateOf(BattleTestFixture.FirstEnemyId(battle))));
	}

	[Fact]
	public void AsteroidBetweenShooterAndEnemyPreventsDamage()
	{
		var playerPos = new Coord(5, 5, 5);
		var enemyPos = playerPos + Coord.Forward * 6;
		var asteroidPos = playerPos + Coord.Forward * 3;
		var battle = TurnOrchestrationTests.CreateOrchestrator(playerPos, enemyPos);
		var grid = battle.Engine.World.Grid;
		var world = battle.PlayerAgent.Sim.World;
		BattleTestWorld.InjectNonUnit(
			world,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));
		var durabilityBefore = TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle)));

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));

		Assert.Equal(durabilityBefore, TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle))));
	}

	[Fact]
	public void EnemyBeforeAsteroidStillTakesDamage()
	{
		var playerPos = new Coord(5, 5, 5);
		var enemyPos = playerPos + Coord.Forward * 2;
		var asteroidPos = playerPos + Coord.Forward * 4;
		var battle = TurnOrchestrationTests.CreateOrchestrator(playerPos, enemyPos);
		var grid = battle.Engine.World.Grid;
		var world = battle.PlayerAgent.Sim.World;
		BattleTestWorld.InjectNonUnit(
			world,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));
		var durabilityBefore = TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle)));

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));

		Assert.True(durabilityBefore > TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle))));
	}

	[Fact]
	public void OffAxisAsteroidDoesNotPreventDamage()
	{
		var playerPos = new Coord(5, 5, 5);
		var enemyPos = playerPos + Coord.Forward * 6;
		var battle = TurnOrchestrationTests.CreateOrchestrator(playerPos, enemyPos);
		var grid = battle.Engine.World.Grid;
		var world = battle.PlayerAgent.Sim.World;
		BattleTestWorld.InjectNonUnit(
			world,
			Asteroid.Create("asteroid", playerPos + Coord.Forward * 3 + Coord.Up, grid, [playerPos + Coord.Forward * 3 + Coord.Up]));
		var durabilityBefore = TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle)));

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));

		Assert.True(durabilityBefore > TotalDurability(battle.PlayerAgent.Sim.StateOf<ActorState>(BattleTestFixture.FirstEnemyId(battle))));
	}

	[Fact]
	public void AffectedCellsExcludeAsteroidAndShadowedCells()
	{
		var playerPos = new Coord(5, 5, 5);
		var asteroidPos = playerPos + Coord.Forward * 3;
		var behind = playerPos + Coord.Forward * 6;
		var battle = TurnOrchestrationTests.CreateOrchestrator(playerPos, behind);
		var grid = battle.Engine.World.Grid;
		var world = battle.PlayerAgent.Sim.World;
		BattleTestWorld.InjectNonUnit(
			world,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));
		var action = new LightningCannonAction(PlayerId);
		var affected = LightningCannonDef.Instance.AffectedCells(action, world);

		Assert.DoesNotContain(asteroidPos, affected);
		Assert.DoesNotContain(behind, affected);
		Assert.Contains(playerPos + Coord.Forward, affected);
	}

	[Fact]
	public void ResolveRecordsBlockedAreaForReplay()
	{
		var playerPos = new Coord(5, 5, 5);
		var asteroidPos = playerPos + Coord.Forward * 3;
		var battle = TurnOrchestrationTests.CreateOrchestrator(
			playerPos,
			playerPos + Coord.Forward * 6);
		var world = battle.PlayerAgent.Sim.World;
		BattleTestWorld.InjectNonUnit(
			world,
			Asteroid.Create("asteroid", asteroidPos, world.Grid, [asteroidPos]));
		var action = new LightningCannonAction(PlayerId);
		var expected = LightningCannonDef.Instance.AffectedCells(action, world);

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(keepRecords: true, action));
		var facts = Assert.Single(
			battle.PlayerAgent.Sim.RecordsFor(0)
				.OfType<GrimSpace.Core.Actions.Record<AreaDamageFacts>>()).Value;

		Assert.Equal(PlayerId, facts.SourceId);
		Assert.Equal(EImpactCause.LightningCannonBurst, facts.Cause);
		Assert.Equal(playerPos, facts.Origin);
		Assert.Equal(expected, facts.Cells);
	}

	[Fact]
	public void IonizedPayloadAddsShieldDamageWithoutIncreasingHullOverflow()
	{
		var playerPos = new Coord(5, 5, 5);
		var enemyPos = EnemyInLightningCannonLine(playerPos);
		var player = Factory.Create(
			ShipInstance.FromSpec(PlayerId, FighterSpec.Instance, ShipCatalog.FullFighterLoadout()),
			ETeam.Player,
			playerPos,
			new UserExecutionAgent());
		var enemy = BattleTestFixture.Enemy(enemyPos);
		var hitFace = BodyFrame.From(enemy.State).HitFaceFrom(playerPos);
		enemy.State.CurrentShieldPoints[hitFace] = (1 * 100);
		var hullBefore = enemy.State.CurrentHullPoints;
		var battle = BattleTestFixture.BeginSimulation(
			player,
			enemy,
			pilotsByActorId: new Dictionary<string, PilotBattleSnapshot?>(StringComparer.Ordinal)
			{
				[PlayerId] = PilotBattleSnapshot.FromSkills("pilot", [EPilotSkillId.IonizedPayload]),
			});

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));

		var previewEnemy = battle.PlayerAgent.Sim.World.StateOf(enemy.State.Id);
		Assert.Equal(0, previewEnemy.CurrentShieldPoints[hitFace]);
		Assert.Equal(hullBefore - 100, previewEnemy.CurrentHullPoints);
	}

	[Fact]
	public void IonizedPayloadConsumesOneAdditionalShieldPoint()
	{
		var playerPos = new Coord(5, 5, 5);
		var enemyPos = EnemyInLightningCannonLine(playerPos);
		var player = Factory.Create(
			ShipInstance.FromSpec(PlayerId, FighterSpec.Instance, ShipCatalog.FullFighterLoadout()),
			ETeam.Player,
			playerPos,
			new UserExecutionAgent());
		var enemy = BattleTestFixture.Enemy(enemyPos);
		var hitFace = BodyFrame.From(enemy.State).HitFaceFrom(playerPos);
		enemy.State.CurrentShieldPoints[hitFace] = (3 * 100);
		var hullBefore = enemy.State.CurrentHullPoints;
		var battle = BattleTestFixture.BeginSimulation(
			player,
			enemy,
			pilotsByActorId: new Dictionary<string, PilotBattleSnapshot?>(StringComparer.Ordinal)
			{
				[PlayerId] = PilotBattleSnapshot.FromSkills("pilot", [EPilotSkillId.IonizedPayload]),
			});

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));

		var previewEnemy = battle.PlayerAgent.Sim.World.StateOf(enemy.State.Id);
		Assert.Equal(0, previewEnemy.CurrentShieldPoints[hitFace]);
		Assert.Equal(hullBefore, previewEnemy.CurrentHullPoints);
	}

	private static Coord EnemyInLightningCannonLine(Coord playerPos) =>
		playerPos + Coord.Forward * 6;
}
