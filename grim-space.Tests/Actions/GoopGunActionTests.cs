using System.Collections.Frozen;
using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Effects;
using GrimSpace.Core.Actions;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Presentation.Interaction;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class GoopGunActionTests
{
	private const string PlayerId = "player";

	[Fact]
	public void ResolveSpendsHeatWithoutArmingRefund()
	{
		var origin = new Coord(5, 5, 5);
		var player = Factory.Create(
			BattleSpawnTestKit.FighterWithGoopGun(PlayerId),
			ETeam.Player,
			origin,
			new UserExecutionAgent());
		var battle = BattleTestFixture.BeginSimulation(
			player,
			BattleTestFixture.Enemy(Coord.Zero),
			BattleTestFixture.Grid(size: 30));
		var spec = CatalogExpectations.DefaultGoopGunSpec();
		var state = battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId);
		StateMountTestKit.GrantHeat(state, spec.HeatCost);
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);

		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));

		Assert.Equal(0, state.Heat);
		Assert.Equal(
			0,
			StateMountTestKit.PendingHeatRefund(
				state,
				EAbilityKind.GoopGun,
				ESpatialOrientation.Retro));
	}

	[Fact]
	public void BindAllocatesTypedGoopHazardId()
	{
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);

		Assert.StartsWith($"{NonUnitTypeSlug.Goop}-", action.GoopHazardId);
	}

	[Fact]
	public void ExecutionRebindsPreviewGoopHazardId()
	{
		var preview = new GoopGunAction(
			PlayerId,
			ESpatialOrientation.Retro,
			Capabilities.PreviewGoopHazardId);
		var choice = new AbilityActivationChoice(
			preview,
			Coord.Zero,
			Coord.Forward,
			Coord.Up,
			AbilityHudCatalog.ForUnit(EType.Fighter)[0].Targeting);

		var execution = Assert.IsType<GoopGunAction>(AbilityActivation.CreateExecutionAction(choice));

		Assert.NotEqual(Capabilities.PreviewGoopHazardId, execution.GoopHazardId);
		Assert.StartsWith($"{NonUnitTypeSlug.Goop}-", execution.GoopHazardId);
	}

	[Fact]
	public void LegalCapabilitiesUsePreviewGoopHazardId()
	{
		var origin = new Coord(5, 5, 5);
		var player = Factory.Create(
			BattleSpawnTestKit.FighterWithGoopGun(PlayerId),
			ETeam.Player,
			origin,
			new UserExecutionAgent());
		var battle = BattleTestFixture.BeginSimulation(
			player,
			BattleTestFixture.Enemy(Coord.Zero),
			BattleTestFixture.Grid(size: 30));
		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 40);

		var goop = Assert.IsType<GoopGunAction>(
			Capabilities.LegalCapabilities(battle.PlayerAgent.Sim, PlayerId)
				.Single(action => action is GoopGunAction));

		Assert.Equal(Capabilities.PreviewGoopHazardId, goop.GoopHazardId);
	}

	[Fact]
	public void ResolveSpawnsGoopHazardWithAffectedCells()
	{
		var playerPos = new Coord(5, 5, 5);
		var battle = CreateGoopGunOrchestrator(playerPos, playerPos + Coord.Forward * 10);
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);
		var expectedCells = GoopGunDef.Instance.AffectedCells(action, battle.PlayerAgent.Sim.World);

		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 40);
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(keepRecords: true, action));
		Assert.True(battle.PlayerAgent.Sim.World.NonUnits.TryGetValue(action.GoopHazardId, out var nonUnit));
		var hazard = Assert.IsType<GoopHazard>(nonUnit);
		Assert.Equal(PlayerId, hazard.ActorId);
		Assert.Equal(expectedCells, hazard.Cells);
		Assert.Equal(hazard.Center, hazard.Frame.Origin);
		var burstAxis = BodyFrame.From(battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId))
			.Step(ESpatialOrientation.Retro);
		Assert.Equal(burstAxis, hazard.Frame.Fore);
		Assert.All(
			hazard.Cells,
			cell => Assert.Equal(0, Coord.Dot(cell - hazard.Center, burstAxis)));
		Assert.Contains(
			new Record<GoopSpawnedFacts>(new GoopSpawnedFacts(
				PlayerId,
				action.GoopHazardId,
				hazard.Center,
				hazard.Cells)),
			battle.PlayerAgent.Sim.RecordsFor(0));
	}

	[Fact]
	public void ResolveRecoilsOppositeMountByRecoilCells()
	{
		var playerPos = new Coord(5, 5, 5);
		var battle = CreateGoopGunOrchestrator(playerPos, playerPos + Coord.Forward * 10);
		var spec = CatalogExpectations.DefaultGoopGunSpec();
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);

		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 40);
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(keepRecords: true, action));

		var state = battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId);
		Assert.Equal(playerPos + state.Fore * spec.RecoilCells, state.Position);
		Assert.Contains(
			new Record<MovedFacts>(new MovedFacts(
				PlayerId,
				playerPos,
				playerPos + state.Fore * spec.RecoilCells)),
			battle.PlayerAgent.Sim.RecordsFor(0));
	}

	[Fact]
	public void ResolveRecoilStopsAtFurthestFreeCell()
	{
		var playerPos = new Coord(5, 5, 5);
		// Enemy sits on the recoil path (fore), so push stops on the free cell before them.
		var battle = CreateGoopGunOrchestrator(playerPos, playerPos + Coord.Forward * 2);
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);

		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 40);
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));

		Assert.Equal(
			playerPos + Coord.Forward,
			battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId).Position);
	}

	[Theory]
	[InlineData(ESpatialOrientation.Forward, ESpatialOrientation.Retro)]
	[InlineData(ESpatialOrientation.Retro, ESpatialOrientation.Forward)]
	public void RecoilDestination_PushesOppositeMount(
		ESpatialOrientation fireMount,
		ESpatialOrientation expectedPush)
	{
		var playerPos = new Coord(5, 5, 5);
		var battle = CreateGoopGunOrchestrator(playerPos, playerPos + Coord.Forward * 10);
		var state = battle.PlayerAgent.Sim.StateOf<ActorState>(PlayerId);
		var destination = GoopGunDef.RecoilDestination(
			battle.PlayerAgent.Sim.World,
			state,
			fireMount,
			recoilCells: 3);

		Assert.Equal(playerPos + BodyFrame.From(state).Step(expectedPush) * 3, destination);
	}

	[Fact]
	public void GoopHazardSurvivesFollowingTurnThenDissipates()
	{
		var playerPos = new Coord(5, 5, 5);
		var battle = CreateGoopGunOrchestrator(playerPos, playerPos + Coord.Forward * 10);
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);

		StateMountTestKit.GrantHeat(battle.Engine.World.StateOf(PlayerId), 40);
		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 40);
		Assert.True(battle.PlayerAgent.Sim.TryEnqueue(action));
		BattleTestActions.CommitAndResolve(battle);

		Assert.Contains(action.GoopHazardId, battle.Engine.World.NonUnits.Keys);

		battle.Engine.AdvanceTick();

		Assert.DoesNotContain(action.GoopHazardId, battle.Engine.World.NonUnits.Keys);
	}

	[Fact]
	public void GoopCore_ChangesAreaRangeDurationRecoilAndCooldown()
	{
		var origin = new Coord(8, 8, 8);
		var ship = ShipInstance.FromCatalog(PlayerId, EType.IndustrialGooper);
		var mount = ship.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.GoopGun).Mount;
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), new CoreItem(
			"goop", ECoreKind.Weapon, 5,
			[
				new CoreModifier(ECoreModifierKind.GoopRange, 1),
				new CoreModifier(ECoreModifierKind.GoopArea, 1),
				new CoreModifier(ECoreModifierKind.GoopDurationTicks, 1),
				new CoreModifier(ECoreModifierKind.GoopRecoilCells, 1),
				new CoreModifier(ECoreModifierKind.GoopHeatCostReductionPercent, 1),
			], EAbilityKind.GoopGun));
		var battle = CreateGoopGunOrchestrator(origin, origin + Coord.Forward * 10, ship);
		var sim = battle.PlayerAgent.Sim;
		var action = GoopGunDef.Instance.Bind(PlayerId, mount.Facet);
		var state = sim.World.StateOf(PlayerId);
		StateMountTestKit.GrantHeat(battle.Engine.World.StateOf(PlayerId), 40);
		StateMountTestKit.GrantHeat(state, 40);
		Assert.True(sim.TryEnqueue(action));
		var hazard = Assert.IsType<GoopHazard>(sim.World.NonUnits[action.GoopHazardId]);
		Assert.Equal(origin - Coord.Forward * 4, hazard.Center);
		Assert.Equal(25, hazard.Cells.Count);
		Assert.Equal(origin + Coord.Forward * 4, state.Position);
		Assert.Equal(0, state.PendingHeatRefund(mount));
		Assert.Equal(0, state.Heat);
		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(state));
		Assert.Equal(state.FindInstalled(mount.Kind, mount.Facet)!.Spec, restored.FindInstalled(mount.Kind, mount.Facet)!.Spec);

		BattleTestActions.CommitAndResolve(battle);
		Assert.Contains(action.GoopHazardId, battle.Engine.World.NonUnits.Keys);
		battle.Engine.AdvanceTick();
		Assert.Contains(action.GoopHazardId, battle.Engine.World.NonUnits.Keys);
		battle.Engine.AdvanceTick();
		Assert.DoesNotContain(action.GoopHazardId, battle.Engine.World.NonUnits.Keys);
	}

	[Fact]
	public void AffectedCellsExcludeCellsBehindGoopOnBurstAxis()
	{
		var playerPos = new Coord(5, 5, 5);
		var pathGoop = playerPos - Coord.Forward * 2;
		var behindPathGoop = playerPos - Coord.Forward * 4;
		var battle = CreateGoopGunOrchestrator(playerPos, playerPos + Coord.Forward * 10);
		var world = battle.PlayerAgent.Sim.World;
		BattleTestWorld.InjectNonUnit(world, CreateGoop("path-goop", pathGoop));
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);
		var affected = GoopGunDef.Instance.AffectedCells(action, world);

		Assert.DoesNotContain(behindPathGoop, affected);
	}

	[Fact]
	public void AffectedCellsExcludeAsteroidOnBurstAndShadowedCells()
	{
		var playerPos = new Coord(5, 5, 5);
		var asteroidPos = playerPos - Coord.Forward * 3;
		var behind = playerPos - Coord.Forward * 6;
		var battle = CreateGoopGunOrchestrator(playerPos, behind);
		var grid = battle.Engine.World.Grid;
		var world = battle.PlayerAgent.Sim.World;
		BattleTestWorld.InjectNonUnit(
			world,
			Asteroid.Create("asteroid", asteroidPos, grid, [asteroidPos]));
		var action = GoopGunDef.Instance.Bind(PlayerId, ESpatialOrientation.Retro);
		var affected = GoopGunDef.Instance.AffectedCells(action, world);

		Assert.DoesNotContain(asteroidPos, affected);
		Assert.DoesNotContain(behind, affected);
		Assert.Contains(asteroidPos + Coord.Up, affected);
	}

	private static GoopHazard CreateGoop(string id, Coord cell) =>
		new()
		{
			Id = id,
			ActorId = PlayerId,
			Center = cell,
			Frame = BodyFrame.WorldAligned(cell),
			Cells = new HashSet<Coord> { cell }.ToFrozenSet(),
		};

	private static BattleOrchestrator CreateGoopGunOrchestrator(
		Coord playerPos, Coord enemyPos, ShipInstance? ship = null)
	{
		var player = Factory.Create(
			ship ?? BattleSpawnTestKit.FighterWithGoopGun(PlayerId),
			ETeam.Player,
			playerPos,
			new UserExecutionAgent());
		var enemy = Factory.Create(
			ShipInstance.FromCatalog("enemy", EType.Fighter),
			ETeam.Enemy,
			enemyPos,
			new IdleEnemyAgent());
		enemy.State.Initiative = 1;
		return BattleTestFixture.BeginSimulation(
			player,
			enemy,
			BattleTestFixture.Grid(size: 30));
	}

	/// <summary>Ends the enemy activation immediately (no action search).</summary>
	private sealed class IdleEnemyAgent : ExecutionAgent<BattleWorld, ActorRuntime>
	{
		protected override void OnPublishIfReady() => Publish([]);
	}
}
