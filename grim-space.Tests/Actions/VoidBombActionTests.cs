using System.Text.Json;
using GrimSpace.Battle;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.ActivationRound;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Units;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class VoidBombActionTests
{
	private const string PlayerId = "player";

	[Fact]
	public void BaselineLauncherUsesBalancedPayloadAndHeatCost()
	{
		var launcher = CatalogExpectations.DefaultVoidBombLauncher();

		Assert.Equal(60, launcher.HeatCost);
		Assert.Equal(0, launcher.HeatGenerated);
		Assert.Equal(2, launcher.FuelTurns);
		Assert.Equal(3, launcher.BlastRadius);
		Assert.Equal((1 * 100), launcher.BlastDamage);
	}

	[Fact]
	public void FireSpawnsTorpedoWithFuelAndSpendsHeat()
	{
		var origin = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(origin, new Coord(0, 0, 0));
		var ship = battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId);
		StateMountTestKit.GrantHeat(ship, CatalogExpectations.DefaultVoidBombLauncherSpec().HeatCost);
		var pose = VoidBombMount.LaunchPose(ship, ESpatialOrientation.Ventral);
		var action = VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral);

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));

		Assert.Equal(0, ship.Heat);
		Assert.Equal(
			0,
			StateMountTestKit.PendingHeatRefund(
				ship,
				EAbilityKind.VoidBombLauncher,
				ESpatialOrientation.Ventral));

		var torpedo = Assert.Single(UnitRegistry.For(battle.PlayerAgent.Sim.World).All, unit => unit.State.Type == EType.VoidBomb);
		Assert.Equal(CatalogExpectations.DefaultVoidBombLauncher().FuelTurns, torpedo.State.FuelRemaining);
		Assert.Equal(pose.Position, torpedo.State.Position);
		Assert.Equal(pose.Fore, torpedo.State.Fore);
		Assert.Equal(ETeam.Player, torpedo.Team);
		Assert.Equal(PlayerId, torpedo.State.ParentId);
	}

	[Fact]
	public void FireCopiesMountedCoreDamageIntoProjectile()
	{
		var battle = TurnOrchestrationTests.CreateOrchestrator(new Coord(5, 5, 5), new Coord(0, 0, 0));
		var ship = ShipInstance.FromCatalog(PlayerId, EType.Fighter);
		var mount = ship.Loadout.InstalledAbilities.Single(ability => ability.Kind == EAbilityKind.VoidBombLauncher).Mount;
		var core = new CoreItem(
			"launcher", ECoreKind.Weapon, 2,
			[
				new CoreModifier(ECoreModifierKind.AbilityDamageFlat, 30),
				new CoreModifier(ECoreModifierKind.AbilityDamagePercent, 20),
			], EAbilityKind.VoidBombLauncher);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), core);
		battle.PlayerAgent.Sim.World.StateOf(PlayerId).Loadout = ship.CreateCombatConfiguration().Loadout;

		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 60);
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(VoidBombDef.Instance.Bind(PlayerId, mount.Facet)));

		var torpedo = Assert.Single(UnitRegistry.For(battle.PlayerAgent.Sim.World).All,
			unit => unit.State.Type == EType.VoidBomb);
		Assert.Equal(156, torpedo.State.RequireProjectile().BlastDamage);
	}

	[Fact]
	public void LauncherCore_ChangesCooldownAndSpawnedBombAcrossReplayAndSave()
	{
		var origin = new Coord(5, 5, 5);
		var enemyPosition = new Coord(5, 4, 9);
		var ship = ShipInstance.FromCatalog(PlayerId, EType.Fighter);
		var mount = ship.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.VoidBombLauncher).Mount;
		var core = new CoreItem(
			"launcher", ECoreKind.Weapon, 4,
			[
				new CoreModifier(ECoreModifierKind.VoidBombFuelTurns, 2),
				new CoreModifier(ECoreModifierKind.VoidBombBlastRadius, 1),
				new CoreModifier(ECoreModifierKind.VoidBombMovementActionPoints, 2),
				new CoreModifier(ECoreModifierKind.VoidBombHeatCostReductionPercent, 5),
			], EAbilityKind.VoidBombLauncher);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), core);
		var paidCost = Assert.IsType<VoidBombLauncherSpec>(
			ship.CreateCombatConfiguration().Loadout.InstalledAbilities
				.Single(ability => ability.Mount == mount).Spec).HeatCost;
		var player = Factory.Create(ship, ETeam.Player, origin, new UserExecutionAgent());
		StateMountTestKit.GrantHeat(player.State, paidCost);
		var battle = BattleTestFixture.BeginSimulation(player, BattleTestFixture.Enemy(enemyPosition));
		var sim = battle.PlayerAgent.Sim;
		var action = VoidBombDef.Instance.Bind(PlayerId, mount.Facet);

		Assert.True(sim.TryEnqueue(action));
		Assert.Equal(0, StateMountTestKit.PendingHeatRefund(sim.World.StateOf(PlayerId), mount.Kind, mount.Facet));
		Assert.Equal(0, sim.World.StateOf(PlayerId).Heat);
		Assert.Contains(enemyPosition, DetonateDef.Instance.AffectedCells(
			sim.World, action.SpawnedUnitId, sim.World.StateOf(action.SpawnedUnitId).Position));
		Assert.True(DetonateDef.Instance.IsLegal(new DetonateAction(action.SpawnedUnitId), sim.World, sim.RuntimeFor(PlayerId)));
		AssertBomb(sim.World.StateOf(action.SpawnedUnitId));

		sim.Reevaluate();
		AssertBomb(sim.World.StateOf(action.SpawnedUnitId));
		AssertBomb(sim.Fork().World.StateOf(action.SpawnedUnitId));
		AssertBomb(sim.ReplayWorld(sim.Actions.Count).StateOf(action.SpawnedUnitId));

		var movement = sim.Fork();
		var movingBomb = movement.World.StateOf(action.SpawnedUnitId);
		movingBomb.Position = new Coord(9, 5, 3);
		movingBomb.Fore = Coord.Forward;
		movingBomb.Dorsal = Coord.Up;
		movingBomb.Starboard = Coord.Cross(Coord.Up, Coord.Forward);
		for (var step = 0; step < 6; step++)
			Assert.True(movement.TryEnqueue(new VoidBombMoveStepAction(action.SpawnedUnitId, ESpatialOrientation.Forward)));
		Assert.False(movement.TryEnqueue(new VoidBombMoveStepAction(action.SpawnedUnitId, ESpatialOrientation.Forward)));

		var options = PersistenceJson.CreateOptions();
		var saved = JsonSerializer.Serialize(SaveDtoMapper.CaptureBattleUnitState(sim.World.StateOf(action.SpawnedUnitId)), options);
		var dto = JsonSerializer.Deserialize<BattleUnitStateDto>(saved, options);
		AssertBomb(SaveDtoMapper.RestoreBattleUnitState(Assert.IsType<BattleUnitStateDto>(dto)));
		var launcherSaved = JsonSerializer.Serialize(SaveDtoMapper.CaptureBattleUnitState(sim.World.StateOf(PlayerId)), options);
		var launcherDto = JsonSerializer.Deserialize<BattleUnitStateDto>(launcherSaved, options);
		var restoredLauncher = SaveDtoMapper.RestoreBattleUnitState(Assert.IsType<BattleUnitStateDto>(launcherDto));
		var restoredSpec = Assert.IsType<VoidBombLauncherSpec>(restoredLauncher.FindInstalled(mount.Kind, mount.Facet)!.Spec);
		Assert.Equal(paidCost, restoredSpec.HeatCost);
		Assert.Equal(4, restoredSpec.FuelTurns);
	}

	private static void AssertBomb(State bomb)
	{
		Assert.Equal(4, bomb.FuelRemaining);
		Assert.Equal(6, bomb.CurrentActionPoints);
		Assert.Equal(6, bomb.Maneuverability.BaseActionPoints);
		var projectile = bomb.RequireProjectile();
		Assert.Equal(4, projectile.FuelTurns);
		Assert.Equal(4, projectile.BlastRadius);
		Assert.Equal(6, projectile.MovementActionPoints);
	}

	[Fact]
	public void SpentHeatBlocksImmediateRefireUntilRefunded()
	{
		var origin = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(origin, new Coord(0, 0, 0));
		var ship = battle.PlayerAgent.Sim.World.StateOf(PlayerId);
		StateMountTestKit.GrantHeat(ship, 60);

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(
			VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral)));
		Assert.False(battle.PlayerAgent.Sim.TryEnqueue(
			VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral)));
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(new LightningCannonAction(PlayerId)));
	}

	[Theory]
	[InlineData(ESpatialOrientation.Forward)]
	[InlineData(ESpatialOrientation.Port)]
	[InlineData(ESpatialOrientation.Starboard)]
	[InlineData(ESpatialOrientation.Retro)]
	[InlineData(ESpatialOrientation.Dorsal)]
	public void FireIllegalFromUnsupportedMount(ESpatialOrientation mountedOn)
	{
		var battle = TurnOrchestrationTests.CreateOrchestrator(new Coord(5, 5, 5), new Coord(0, 0, 0));

		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 60);
		Assert.False(battle.PlayerAgent.Sim.TryEnqueue(VoidBombDef.Instance.Bind(PlayerId, mountedOn)));
	}

	[Fact]
	public void FighterCapabilitiesIncludeTorpedo()
	{
		var weapons = Capabilities.AbilitiesFor(EType.Fighter);

		Assert.Contains(weapons, def => def is VoidBombDef);
	}

	[Fact]
	public void TurnUpkeepLeavesPendingHeatRefundIntact()
	{
		var origin = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(origin, new Coord(0, 0, 0));
		StateMountTestKit.SetPendingHeatRefund(battle.Engine.World.StateOf(PlayerId), EAbilityKind.VoidBombLauncher, 2);

		BattleTestActions.CommitAndResolve(battle);

		Assert.Equal(2, StateMountTestKit.PendingHeatRefund(battle.Engine.World.StateOf(PlayerId), EAbilityKind.VoidBombLauncher));
	}

	[Fact]
	public void ResolveTurnActivatesSpawnedTorpedoSameCycle()
	{
		var origin = new Coord(5, 5, 5);
		var battle = TurnOrchestrationTests.CreateOrchestrator(origin, new Coord(0, 0, 0));
		var launch = VoidBombMount.LaunchPose(
			battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId),
			ESpatialOrientation.Ventral);
		StateMountTestKit.GrantHeat(battle.Engine.World.StateOf(PlayerId), 60);
		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 60);
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(
			VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral)));

		var replay = BattleTestActions.CommitAndResolve(battle);

		var torpedo = Assert.Single(
			UnitRegistry.For(battle.Engine.World).All,
			unit => unit.State.Type == EType.VoidBomb && unit.Team == ETeam.Player);
		Assert.Equal(CatalogExpectations.DefaultVoidBombLauncher().FuelTurns - 1, torpedo.State.FuelRemaining);
		Assert.NotEqual(launch.Position, torpedo.State.Position);
		Assert.Contains(replay.Actions, action => action is VoidBombAction);
		Assert.Contains(
			replay.History,
			entry => entry is Record<SpawnFacts> { Value: var spawn }
				&& spawn.TargetId == torpedo.State.Id);
		Assert.Contains(
			replay.History,
			entry => entry is Record<UnitActivationRoundPhase> { Value: var phase }
				&& phase.UnitId == torpedo.State.Id
				&& phase.Phase == EUnitActivationPhase.End);
		Assert.Contains(
			replay.Actions,
			action => action is VoidBombMoveStepAction && action.ActorId == torpedo.State.Id);
		Assert.Contains(
			replay.Actions,
			action => action is FuelBurnAction && action.ActorId == torpedo.State.Id);
	}

	[Fact]
	public void QueuedTorpedoKeepsSpawnedIdAcrossReevaluationForkAndReplay()
	{
		var battle = TurnOrchestrationTests.CreateOrchestrator(
			new Coord(5, 5, 5),
			new Coord(0, 0, 0));
		StateMountTestKit.GrantHeat(battle.Engine.World.StateOf(PlayerId), 60);
		BattleTestFixture.ResetPlayerPlanning(battle);
		var sim = battle.PlayerAgent.Sim;
		var action = VoidBombDef.Instance.Bind(PlayerId, ESpatialOrientation.Ventral);

		Assert.True(sim.TryEnqueue(action));
		AssertSpawned(sim.World, action.SpawnedUnitId);

		sim.Reevaluate();
		AssertSpawned(sim.World, action.SpawnedUnitId);
		AssertSpawned(sim.Fork().World, action.SpawnedUnitId);
		AssertSpawned(sim.ReplayWorld(sim.Actions.Count), action.SpawnedUnitId);
	}

	private static void AssertSpawned(GrimSpace.Battle.World.BattleWorld world, string unitId) =>
		Assert.True(UnitRegistry.For(world).TryGet(unitId, out _));
}
