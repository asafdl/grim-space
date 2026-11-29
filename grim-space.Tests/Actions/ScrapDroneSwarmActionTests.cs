using System.Text.Json;
using GrimSpace.Battle;
using GrimSpace.Units.Maneuvering;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.World;
using GrimSpace.Math.Grid;
using GrimSpace.Battle.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units;
using GrimSpace.Battle.Player;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class ScrapDroneSwarmActionTests
{
	private const string PlayerId = "player";

	private static int TotalShieldPoints(GrimSpace.Battle.Units.State state)
	{
		var total = 0;
		foreach (var face in Enum.GetValues<ESpatialOrientation>())
			total += state.CurrentShieldPoints[face];
		return total;
	}

	[Fact]
	public void ScrapDroneSwarmAppliesResolveImmediately()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginScrapSimulation(origin);
		var swarm = new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Port);

		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.RepurposedMiner, EAbilityKind.ScrapDroneSwarm), StateMountTestKit.UsesRemaining(battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId), EAbilityKind.ScrapDroneSwarm));
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(swarm));
		Assert.Equal(CatalogExpectations.UsesPerTurn(EType.RepurposedMiner, EAbilityKind.ScrapDroneSwarm) - 1, StateMountTestKit.UsesRemaining(battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId), EAbilityKind.ScrapDroneSwarm));
		Assert.False(battle.PlayerAgent.Sim.TryEnqueue(swarm));
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Starboard)));
		Assert.Equal(0, StateMountTestKit.UsesRemaining(
			battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId),
			EAbilityKind.ScrapDroneSwarm));
	}

	[Fact]
	public void ScrapDroneSwarmLegalWhenBurstHasNoInBoundsCells()
	{
		var grid = BattleTestFixture.Grid(1);
		var battle = BattleTestFixture.BeginSimulation(
			BattleTestFixture.ScrapPlayer(Coord.Zero),
			BattleTestFixture.Enemy(Coord.Zero),
			grid);
		var action = new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Port);
		Assert.Empty(ScrapDroneSwarmDef.Instance.AffectedCells(action, battle.PlayerAgent.Sim.World));
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));
	}

	[Fact]
	public void ScrapDroneSwarmAppliesDamageWithoutApPenalty()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginScrapSimulation(origin);
		var action = new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Starboard);
		var cells = ScrapDroneSwarmDef.Instance.AffectedCells(action, battle.PlayerAgent.Sim.World);
		var enemy = UnitRegistry.For(battle.PlayerAgent.Sim.World).All.First(unit => unit.State.Id != PlayerId);
		enemy.State.Position = cells.First();
		var shieldsBefore = TotalShieldPoints(enemy.State);

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));

		Assert.Equal(shieldsBefore - CatalogExpectations.ScrapDroneSwarmDamage(), TotalShieldPoints(enemy.State));
	}

	[Fact]
	public void AsteroidBetweenActorAndEnemyDoesNotSuppressSwarmDamage()
	{
		var origin = new Coord(5, 5, 5);
		var battle = BattleTestFixture.BeginScrapSimulation(origin);
		var grid = battle.PlayerAgent.Sim.World.Grid;
		var action = new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Starboard);
		var cells = ScrapDroneSwarmDef.Instance.AffectedCells(action, battle.PlayerAgent.Sim.World);
		var enemy = UnitRegistry.For(battle.PlayerAgent.Sim.World).All.First(unit => unit.State.Id != PlayerId);
		var targetCell = cells.First();
		enemy.State.Position = targetCell;
		var shooterPos = battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId).Position;
		var asteroidPos = new Coord(
			(shooterPos.X + targetCell.X) / 2,
			(shooterPos.Y + targetCell.Y) / 2,
			(shooterPos.Z + targetCell.Z) / 2);
		BattleTestWorld.InjectNonUnit(
			battle.PlayerAgent.Sim.World,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));
		var shieldsBefore = TotalShieldPoints(enemy.State);

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));

		Assert.Equal(shieldsBefore - CatalogExpectations.ScrapDroneSwarmDamage(), TotalShieldPoints(enemy.State));
	}

	[Fact]
	public void ScrapDroneSwarmHealsAlliesInBurst()
	{
		var origin = new Coord(5, 5, 5);
		var player = BattleTestFixture.ScrapPlayer(origin);
		var ally = Factory.Create(
			ShipInstance.FromCatalog("ally", EType.Fighter),
			ETeam.Player,
			origin + Coord.Forward * 4,
			new UserExecutionAgent());
		var distantEnemy = BattleTestFixture.Enemy(origin + Coord.Forward * 8);
		var battle = BattleTestFixture.BeginSimulation(player, [ally, distantEnemy]);
		var world = battle.PlayerAgent.Sim.World;
		var allyUnit = UnitRegistry.For(world).All.First(unit => unit.State.Id == "ally");
		var burstCell = BodyFrame.From(world.StateOf(PlayerId)).ToWorld(0, -1, 0);
		allyUnit.State.CurrentHullPoints = 100;
		allyUnit.State.Position = burstCell;
		var action = new ScrapDroneSwarmAction(PlayerId, ESpatialOrientation.Starboard);
		Assert.Contains(burstCell, ScrapDroneSwarmDef.Instance.AffectedCells(action, world));

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));

		Assert.Equal(200, allyUnit.State.CurrentHullPoints);
	}

	[Fact]
	public void SwarmCore_IncreasesHealingRangeAndUsesAcrossReplayAndSave()
	{
		var origin = new Coord(5, 5, 5);
		var ship = ShipInstance.FromCatalog(PlayerId, EType.RepurposedMiner);
		var mount = ship.Loadout.InstalledAbilities.Single(a =>
			a.Kind == EAbilityKind.ScrapDroneSwarm && a.MountedOn == ESpatialOrientation.Port).Mount;
		var core = new CoreItem(
			"swarm", ECoreKind.Weapon, 3,
			[
				new CoreModifier(ECoreModifierKind.SwarmHealingPercent, 20),
				new CoreModifier(ECoreModifierKind.SwarmBurstRange, 1),
				new CoreModifier(ECoreModifierKind.SwarmUsesPerTurn, 1),
			], EAbilityKind.ScrapDroneSwarm);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), core);
		var player = Factory.Create(ship, ETeam.Player, origin, new UserExecutionAgent());
		player.State.Statuses.Add(new HealBonus());
		var allyPosition = BodyFrame.From(player.State).ToWorld(0, 4, 0);
		var ally = Factory.Create(
			ShipInstance.FromCatalog("ally", EType.Fighter), ETeam.Player, allyPosition, new UserExecutionAgent());
		ally.State.CurrentHullPoints = 10;
		var battle = BattleTestFixture.BeginSimulation(player, [ally, BattleTestFixture.Enemy(Coord.Zero)]);
		var sim = battle.PlayerAgent.Sim;
		var action = new ScrapDroneSwarmAction(PlayerId, mount.Facet);
		Assert.Contains(allyPosition, ScrapDroneSwarmDef.Instance.AffectedCells(action, sim.World));
		Assert.DoesNotContain(allyPosition, ScrapDroneSwarmSpec.Baseline.GetArea(
			origin, BodyFrame.From(player.State).Step(mount.Facet), player.State.Fore, player.State.Dorsal));
		Assert.Equal(2, sim.World.StateOf(PlayerId).MountRuntimeFor(mount).UsesRemaining);

		Assert.True(sim.TryEnqueue(action));
		Assert.Equal(154, sim.World.StateOf("ally").CurrentHullPoints);
		Assert.True(sim.TryEnqueue(action));
		Assert.Equal(200, sim.World.StateOf("ally").CurrentHullPoints);
		Assert.False(sim.TryEnqueue(action));
		Assert.Equal(2, sim.World.StateOf(PlayerId).MountRuntimeFor(
			new AbilityMount(EAbilityKind.ScrapDroneSwarm, ESpatialOrientation.Starboard)).UsesRemaining);

		var upkeep = new TurnUpkeepEffect();
		upkeep.Apply(sim.World, sim.RuntimeFor(PlayerId), PlayerId);
		Assert.Equal(2, sim.World.StateOf(PlayerId).MountRuntimeFor(mount).UsesRemaining);
		upkeep.Undo(sim.World, sim.RuntimeFor(PlayerId), PlayerId);
		Assert.Equal(0, sim.World.StateOf(PlayerId).MountRuntimeFor(mount).UsesRemaining);

		sim.Reevaluate();
		Assert.Equal(200, sim.World.StateOf("ally").CurrentHullPoints);
		Assert.Equal(200, sim.Fork().World.StateOf("ally").CurrentHullPoints);
		Assert.Equal(200, sim.ReplayWorld(sim.Actions.Count).StateOf("ally").CurrentHullPoints);
		var options = PersistenceJson.CreateOptions();
		var saved = JsonSerializer.Serialize(SaveDtoMapper.CaptureBattleUnitState(sim.World.StateOf(PlayerId)), options);
		var dto = JsonSerializer.Deserialize<BattleUnitStateDto>(saved, options);
		var restored = SaveDtoMapper.RestoreBattleUnitState(Assert.IsType<BattleUnitStateDto>(dto));
		var installed = restored.FindInstalled(mount.Kind, mount.Facet)!;
		var spec = Assert.IsType<ScrapDroneSwarmSpec>(installed.Spec);
		Assert.Equal(120, spec.Heal);
		Assert.Equal(3, spec.BurstRange);
		Assert.Equal(2, spec.UsesPerTurn);
		Assert.Equal(0, restored.MountRuntimeFor(mount).UsesRemaining);
	}

	[Fact]
	public void SwarmHealingReductions_StackMultiplicativelyWithPilotBonus()
	{
		var origin = new Coord(5, 5, 5);
		var ship = ShipInstance.FromCatalog(PlayerId, EType.RepurposedMiner);
		var mount = ship.Loadout.InstalledAbilities.Single(a =>
			a.Kind == EAbilityKind.ScrapDroneSwarm && a.MountedOn == ESpatialOrientation.Port).Mount;
		var core = new CoreItem(
			"swarm", ECoreKind.Weapon, 2,
			[
				new CoreModifier(ECoreModifierKind.SwarmHealingPercent, -20),
				new CoreModifier(ECoreModifierKind.SwarmHealingPercent, -20),
			], EAbilityKind.ScrapDroneSwarm);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), core);
		var player = Factory.Create(ship, ETeam.Player, origin, new UserExecutionAgent());
		player.State.Statuses.Add(new HealBonus());
		var ally = Factory.Create(
			ShipInstance.FromCatalog("ally", EType.Fighter), ETeam.Player,
			BodyFrame.From(player.State).ToWorld(0, 1, 0), new UserExecutionAgent());
		ally.State.CurrentHullPoints = 10;
		var battle = BattleTestFixture.BeginSimulation(player, [ally, BattleTestFixture.Enemy(Coord.Zero)]);

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new ScrapDroneSwarmAction(PlayerId, mount.Facet)));

		Assert.Equal(87, battle.PlayerAgent.Sim.World.StateOf("ally").CurrentHullPoints);
	}
}
