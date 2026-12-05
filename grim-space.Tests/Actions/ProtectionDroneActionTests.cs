using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.Statuses;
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
public sealed class ProtectionDroneActionTests
{
	private const string PlayerId = "player";
	private const string AllyId = "ally";

	[Fact]
	public void Discover_YieldsAllyTargetsOnly()
	{
		var (player, ally, battle) = BattleWithAlly();
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		StateMountTestKit.GrantHeat(player.State, 40);
		var discovered = ProtectionDroneDef.Instance.Discover(battle.Engine.World, runtime, PlayerId).ToArray();

		Assert.Equal([AllyId], discovered.OfType<ProtectionDroneAction>().Select(action => action.TargetId));
		Assert.False(ProtectionDroneDef.Instance.IsLegal(
			ProtectionDroneDef.Instance.Bind(PlayerId, PlayerId),
			battle.Engine.World,
			runtime));
		Assert.False(ProtectionDroneDef.Instance.IsLegal(
			ProtectionDroneDef.Instance.Bind(PlayerId, "enemy"),
			battle.Engine.World,
			runtime));
		_ = player;
		_ = ally;
	}

	[Fact]
	public void Apply_GrantsBuffOnAllySchedulesExpiryAndSetsCooldown()
	{
		var (player, ally, battle) = BattleWithAlly();
		var installed = player.State.FindInstalled(EAbilityKind.ProtectionDrone)
			?? throw new InvalidOperationException("Protection Drone mount missing.");
		var spec = (ProtectionDroneSpec)installed.Spec;

		StateMountTestKit.GrantHeat(player.State, spec.HeatCost);
		BattleTestApply.TryApplyOne(
			ProtectionDroneDef.Instance.Bind(PlayerId, AllyId),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId);

		Assert.True(ally.State.Has<ProtectionDroneBuff>());
		Assert.False(player.State.Has<ProtectionDroneBuff>());
		Assert.Equal(0, player.State.Heat);
		Assert.Equal(0, player.State.PendingHeatRefund(installed.Mount));
		Assert.Contains(
			battle.Engine.World.ActivationRoundLists.EntriesFor(AllyId),
			entry => entry.Action is ClearProtectionDroneBuffAction clear
				&& clear.ActorId == AllyId
				&& entry.RoundsRemaining == spec.BuffDurationEndPasses);

		BattleTestApply.CommitActivationRoundEndPasses(
			battle,
			AllyId,
			spec.BuffDurationEndPasses);

		Assert.False(ally.State.Has<ProtectionDroneBuff>());
	}

	[Fact]
	public void BuffFactsReplayActivationAndExpiryIndependentlyOfUndo()
	{
		var (_, ally, battle) = BattleWithAlly();
		var world = battle.Engine.World;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var replay = new ReplayState(new Dictionary<string, State> { [AllyId] = ally.State });
		var grant = new SetProtectionDroneBuffActiveEffect(AllyId, new ProtectionDroneBuff(72));
		var activated = Assert.IsType<Record<ProtectionDroneChangedFacts>>(
			Assert.Single(grant.Apply(world, runtime, PlayerId))).Value;

		Assert.Equal(PlayerId, activated.SourceId);
		Assert.Equal(AllyId, activated.TargetId);
		Assert.Equal(72, Assert.IsType<ProtectionDroneBuff>(activated.Status).DamageTakenPercent);
		grant.Undo(world, runtime, PlayerId);
		Assert.False(ally.State.Has<ProtectionDroneBuff>());

		replay.ApplyProtectionDrone(activated);
		Assert.Equal(72, replay.StateOf(AllyId).StatusOf<ProtectionDroneBuff>()!.DamageTakenPercent);
		replay.ApplyProtectionDrone(activated);
		Assert.Single(replay.StateOf(AllyId).Statuses.OfType<ProtectionDroneBuff>());

		grant.Apply(world, runtime, PlayerId);
		var expiry = new SetProtectionDroneBuffActiveEffect(AllyId, null);
		var expired = Assert.IsType<Record<ProtectionDroneChangedFacts>>(
			Assert.Single(expiry.Apply(world, runtime, AllyId))).Value;
		Assert.Null(expired.Status);
		expiry.Undo(world, runtime, AllyId);
		replay.ApplyProtectionDrone(expired);
		Assert.False(replay.StateOf(AllyId).Has<ProtectionDroneBuff>());
		Assert.True(ally.State.Has<ProtectionDroneBuff>());
	}

	[Fact]
	public void ClearingMissingBuffEmitsNoDroneFact()
	{
		var (_, _, battle) = BattleWithAlly();
		Assert.Empty(new SetProtectionDroneBuffActiveEffect(AllyId, null).Apply(
			battle.Engine.World, battle.Engine.ActorRuntimes.For(PlayerId), AllyId));
	}

	[Fact]
	public void ProtectionDroneCore_AppliesAdjustedValuesToAllyAndSurvivesSave()
	{
		var ship = ShipInstance.FromCatalog(PlayerId, EType.RepurposedMiner);
		var mount = ship.Loadout.InstalledAbilities.Single(a => a.Kind == EAbilityKind.ProtectionDrone).Mount;
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, mount.Kind), new CoreItem(
			"drone", ECoreKind.Weapon, 3,
			[
				new CoreModifier(ECoreModifierKind.ProtectionDroneDamageReductionPercent, 20),
				new CoreModifier(ECoreModifierKind.ProtectionDroneDuration, 1),
				new CoreModifier(ECoreModifierKind.ProtectionDroneHeatCostReductionPercent, 1),
			], EAbilityKind.ProtectionDrone));
		var (player, ally, battle) = BattleWithAlly(ship);
		var world = battle.Engine.World;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		StateMountTestKit.GrantHeat(player.State, 40);
		Assert.True(BattleTestApply.TryApplyOne(ProtectionDroneDef.Instance.Bind(PlayerId, AllyId), world, runtime, PlayerId));
		Assert.Equal(72, ally.State.StatusOf<ProtectionDroneBuff>()!.DamageTakenPercent);
		Assert.Equal(0, player.State.PendingHeatRefund(mount));
		Assert.Equal(0, player.State.Heat);
		Assert.Contains(world.ActivationRoundLists.EntriesFor(AllyId), entry =>
			entry.Action is ClearProtectionDroneBuffAction && entry.RoundsRemaining == 3);
		var restored = SaveDtoMapper.RestoreBattleUnitState(SaveDtoMapper.CaptureBattleUnitState(ally.State));
		Assert.Equal(72, restored.StatusOf<ProtectionDroneBuff>()!.DamageTakenPercent);
		var display = GrimSpace.Battle.Player.UnitDisplayState.Capture(ally.State, runtime);
		Assert.Contains("28%", Assert.Single(BattleStatusDisplay.Capture(display)).Tooltip.Body);

		BattleTestApply.CommitActivationRoundEndPasses(battle, AllyId, 2);
		Assert.True(ally.State.Has<ProtectionDroneBuff>());
		BattleTestApply.CommitActivationRoundEndPasses(battle, AllyId, 1);
		Assert.False(ally.State.Has<ProtectionDroneBuff>());
	}

	[Fact]
	public void Apply_IllegalWhileUnaffordableOrTargetAlreadyBuffed()
	{
		var (player, ally, battle) = BattleWithAlly();
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var world = battle.Engine.World;
		StateMountTestKit.GrantHeat(player.State, 40);
		var action = ProtectionDroneDef.Instance.Bind(PlayerId, AllyId);

		BattleTestApply.TryApplyOne(action, world, runtime, PlayerId);

		Assert.False(ProtectionDroneDef.Instance.IsLegal(action, world, runtime));

		StateMountTestKit.GrantHeat(player.State, 40);
		Assert.False(ProtectionDroneDef.Instance.IsLegal(action, world, runtime));

		ally.State.RemoveStatus<ProtectionDroneBuff>();
		Assert.True(ProtectionDroneDef.Instance.IsLegal(action, world, runtime));
	}

	[Fact]
	public void Spend_DoesNotArmMountedHeatRefund()
	{
		var (player, _, battle) = BattleWithAlly();
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var installed = player.State.FindInstalled(EAbilityKind.ProtectionDrone)
			?? throw new InvalidOperationException("Protection Drone mount missing.");
		var spec = (ProtectionDroneSpec)installed.Spec;
		StateMountTestKit.GrantHeat(player.State, spec.HeatCost);

		BattleTestApply.TryApplyOne(
			ProtectionDroneDef.Instance.Bind(PlayerId, AllyId),
			battle.Engine.World,
			runtime,
			PlayerId);

		Assert.Equal(0, player.State.PendingHeatRefund(installed.Mount));
		Assert.Equal(0, player.State.Heat);
	}

	[Fact]
	public void HudCatalog_ExposesTargetPickForProtectionDrone()
	{
		var (player, _, battle) = BattleWithAlly();
		var specs = AbilityHudCatalog.ForActor(
			player.State,
			battle.Engine.ActorRuntimes.For(PlayerId));

		var spec = Assert.Single(specs, row => row.Mode == EPlayerMode.ProtectionDrone);
		Assert.NotNull(spec.TargetPick);
		Assert.Same(ProtectionDroneDef.Instance, spec.Def);
		Assert.Equal(1, spec.TargetPick!.MinPicks);
		Assert.Equal(1, spec.TargetPick.MaxPicks);
	}

	[Fact]
	public void LegalCapabilities_IncludesProtectionDroneWhenAllyExists()
	{
		var (player, _, battle) = BattleWithAlly();
		StateMountTestKit.GrantHeat(player.State, 40);
		StateMountTestKit.GrantHeat(battle.PlayerAgent.Sim.World.StateOf(PlayerId), 40);

		Assert.Contains(
			Capabilities.LegalCapabilities(battle.PlayerAgent.Sim, PlayerId),
			action => action is ProtectionDroneAction);
	}

	private static (Unit Player, Unit Ally, BattleOrchestrator Battle) BattleWithAlly(ShipInstance? ship = null)
	{
		var player = Factory.Create(
			ship ?? ShipInstance.FromCatalog(PlayerId, EType.RepurposedMiner),
			ETeam.Player,
			new Coord(5, 5, 5),
			BattleAgentFactory.Create(EBattleAgentKind.Player));
		var ally = BattleTestFixture.Ally(new Coord(6, 5, 5), AllyId);
		var enemy = BattleTestFixture.Enemy(new Coord(0, 0, 0));
		var battle = BattleTestFixture.BeginSimulation(player, [ally, enemy]);
		return (player, ally, battle);
	}
}
