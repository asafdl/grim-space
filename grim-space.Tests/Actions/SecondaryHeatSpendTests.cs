using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class SecondaryHeatSpendTests
{
	private const string PlayerId = "player";

	[Theory]
	[InlineData(EAbilityKind.GoopGun, EType.IndustrialGooper, 39, false)]
	[InlineData(EAbilityKind.GoopGun, EType.IndustrialGooper, 40, true)]
	[InlineData(EAbilityKind.GoopGun, EType.IndustrialGooper, 41, true)]
	[InlineData(EAbilityKind.ProtectionDrone, EType.RepurposedMiner, 39, false)]
	[InlineData(EAbilityKind.ProtectionDrone, EType.RepurposedMiner, 40, true)]
	[InlineData(EAbilityKind.ProtectionDrone, EType.RepurposedMiner, 41, true)]
	[InlineData(EAbilityKind.RoadsWeDontNeedRoads, EType.Rogue, 69, false)]
	[InlineData(EAbilityKind.RoadsWeDontNeedRoads, EType.Rogue, 70, true)]
	[InlineData(EAbilityKind.RoadsWeDontNeedRoads, EType.Rogue, 71, true)]
	[InlineData(EAbilityKind.VoidBombLauncher, EType.Fighter, 59, false)]
	[InlineData(EAbilityKind.VoidBombLauncher, EType.Fighter, 60, true)]
	[InlineData(EAbilityKind.VoidBombLauncher, EType.Fighter, 61, true)]
	[InlineData(EAbilityKind.MinerBay, EType.Carrier, 59, false)]
	[InlineData(EAbilityKind.MinerBay, EType.Carrier, 60, true)]
	[InlineData(EAbilityKind.MinerBay, EType.Carrier, 61, true)]
	public void AffordabilityThresholdsMatchExactPrices(
		EAbilityKind kind,
		EType chassis,
		int heat,
		bool affordable)
	{
		var ship = ShipInstance.FromCatalog(PlayerId, chassis);
		var player = Factory.Create(ship, ETeam.Player, new Coord(5, 5, 5), new UserExecutionAgent());
		var battle = BattleTestFixture.BeginSimulation(player, BattleTestFixture.Enemy(new Coord(0, 0, 0)));
		var state = battle.Engine.World.StateOf(PlayerId);
		var installed = state.FindInstalled(kind)
			?? throw new InvalidOperationException($"{kind} missing on {chassis}.");
		StateMountTestKit.GrantHeat(state, heat);

		Assert.Equal(affordable, state.CanUseMountedAbility(installed.Mount));
	}

	[Fact]
	public void CoolingOutOfOverdriveReenablesAffordableSecondaryAndCapacityBlocksAgain()
	{
		var ship = ShipInstance.FromCatalog(PlayerId, EType.Rogue);
		var player = Factory.Create(ship, ETeam.Player, new Coord(5, 5, 5), new UserExecutionAgent());
		var battle = BattleTestFixture.BeginSimulation(player, BattleTestFixture.Enemy(new Coord(0, 0, 0)));
		var state = battle.Engine.World.StateOf(PlayerId);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var mount = state.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		var capacity = state.HeatProfile.EffectiveCapacity;

		_ = new HeatChangeEffect(capacity).Apply(battle.Engine.World, runtime, PlayerId);
		Assert.True(state.Overdrive);
		Assert.False(state.CanUseMountedAbility(mount));

		_ = new HeatChangeEffect(-(capacity - 80)).Apply(battle.Engine.World, runtime, PlayerId);
		Assert.False(state.Overdrive);
		Assert.Equal(80, state.Heat);
		Assert.True(state.CanUseMountedAbility(mount));

		_ = new HeatChangeEffect(capacity).Apply(battle.Engine.World, runtime, PlayerId);
		Assert.True(state.Overdrive);
		Assert.False(state.CanUseMountedAbility(mount));
	}

	[Fact]
	public void DiscountedTeleportPaymentEntitlementAndRefundShareSameInteger()
	{
		var ship = ShipInstance.FromCatalog(PlayerId, EType.Rogue);
		ship = ship.WithCoreAtSlot(new CoreSlot(ECoreKind.Weapon, EAbilityKind.RoadsWeDontNeedRoads), new CoreItem(
			"jump", ECoreKind.Weapon, 1,
			[new CoreModifier(ECoreModifierKind.TeleportHeatCostReductionPercent, 10)],
			EAbilityKind.RoadsWeDontNeedRoads));
		var landing = new Coord(5, 5, 9);
		var player = Factory.Create(ship, ETeam.Player, new Coord(5, 5, 5), new UserExecutionAgent());
		var enemy = BattleTestFixture.Enemy(landing + Coord.Up * 2);
		enemy.State.CurrentHullPoints = 50;
		enemy.State.CurrentShieldPoints.Fill(0);
		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		var sim = battle.PlayerAgent.Sim;
		var state = sim.World.StateOf(PlayerId);
		var mount = state.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		var paid = Assert.IsType<RoadsWeDontNeedRoadsSpec>(state.FindInstalled(mount.Kind, mount.Facet)!.Spec).HeatCost;
		Assert.Equal(63, paid);

		StateMountTestKit.GrantHeat(state, paid);
		Assert.True(sim.TryEnqueue(true, new RoadsWeDontNeedRoadsAction(PlayerId, landing)));
		Assert.Equal(0, state.Heat);
		Assert.Equal(paid, state.PendingHeatRefund(mount));
		Assert.True(sim.TryEnqueue(true, new HighVelocityRodAction(PlayerId, ESpatialOrientation.Dorsal)));
		Assert.Equal(0, state.PendingHeatRefund(mount));
		Assert.Equal(paid + 20, state.Heat);
	}

	[Fact]
	public void OverheatSuppressesRefundButRetainsEntitlementUntilLaterKill()
	{
		var (battle, player, enemy) = RogueBattle();
		var mount = player.State.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		player.State.MountRuntimeFor(mount).PendingHeatRefund = 70;
		player.State.Overheat = true;
		player.State.Heat = 0;
		enemy.State.CurrentHullPoints = 50;
		enemy.State.CurrentShieldPoints.Fill(0);
		var runtime = battle.Engine.ActorRuntimes.For(player.State.Id);
		var records = new List<IRecord>();

		BattleEffectTestKit.ApplyEffects(
			new HighVelocityRodAction(player.State.Id, ESpatialOrientation.Forward),
			battle.Engine.World,
			runtime,
			[
				new DamageUnitEffect(
					EImpactCause.HighVelocityRod,
					enemy.State.Id,
					player.State.Position,
					100),
			],
			records);

		Assert.Equal(70, player.State.PendingHeatRefund(mount));
		Assert.Equal(0, player.State.Heat);
		Assert.Empty(records.OfType<Record<HeatChangedFacts>>()
			.Where(record => record.Value.Reason == EHeatChangeReason.KillRefund));

		player.State.Overheat = false;
		var second = Factory.Create(
			ShipInstance.FromCatalog("enemy-b", EType.Fighter),
			ETeam.Enemy,
			new Coord(6, 5, 5),
			new AiController());
		second.State.CurrentHullPoints = 50;
		second.State.CurrentShieldPoints.Fill(0);
		UnitRegistry.For(battle.Engine.World).Add(second);
		records.Clear();
		BattleEffectTestKit.ApplyEffects(
			new HighVelocityRodAction(player.State.Id, ESpatialOrientation.Forward),
			battle.Engine.World,
			runtime,
			[
				new DamageUnitEffect(
					EImpactCause.HighVelocityRod,
					second.State.Id,
					player.State.Position,
					100),
			],
			records);

		Assert.Equal(0, player.State.PendingHeatRefund(mount));
		Assert.Equal(70, player.State.Heat);
		Assert.Single(records.OfType<Record<HeatChangedFacts>>()
			.Where(record => record.Value.Reason == EHeatChangeReason.KillRefund));
	}

	[Fact]
	public void SuccessiveTeleportsReplacePendingEntitlement()
	{
		var battle = CreateRogueSimBattle();
		var sim = battle.PlayerAgent.Sim;
		var state = sim.World.StateOf(PlayerId);
		var mount = state.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		StateMountTestKit.GrantHeat(state, 100);

		Assert.True(sim.TryEnqueue(true, new RoadsWeDontNeedRoadsAction(PlayerId, new Coord(5, 5, 9))));
		Assert.Equal(70, state.PendingHeatRefund(mount));
		Assert.Equal(30, state.Heat);

		StateMountTestKit.GrantHeat(state, 100);
		Assert.True(sim.TryEnqueue(true, new RoadsWeDontNeedRoadsAction(PlayerId, new Coord(5, 5, 5))));
		Assert.Equal(70, state.PendingHeatRefund(mount));
		Assert.Equal(30, state.Heat);
	}

	[Fact]
	public void MultiKillAttackRefundsOneEntitlementOnly()
	{
		var (battle, player, first) = RogueBattle();
		var second = Factory.Create(
			ShipInstance.FromCatalog("enemy-b", EType.Fighter),
			ETeam.Enemy,
			new Coord(6, 5, 5),
			new AiController());
		second.State.CurrentHullPoints = 50;
		second.State.CurrentShieldPoints.Fill(0);
		first.State.CurrentHullPoints = 50;
		first.State.CurrentShieldPoints.Fill(0);
		UnitRegistry.For(battle.Engine.World).Add(second);
		var mount = player.State.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		player.State.MountRuntimeFor(mount).PendingHeatRefund = 70;
		var runtime = battle.Engine.ActorRuntimes.For(player.State.Id);
		var records = new List<IRecord>();

		BattleEffectTestKit.ApplyEffects(
			new HighVelocityRodAction(player.State.Id, ESpatialOrientation.Forward),
			battle.Engine.World,
			runtime,
			[
				new DamageUnitEffect(
					EImpactCause.HighVelocityRod,
					first.State.Id,
					player.State.Position,
					100),
				new DamageUnitEffect(
					EImpactCause.HighVelocityRod,
					second.State.Id,
					player.State.Position,
					100),
			],
			records);

		Assert.False(first.State.IsAlive);
		Assert.False(second.State.IsAlive);
		Assert.Equal(0, player.State.PendingHeatRefund(mount));
		Assert.Equal(70, player.State.Heat);
		Assert.Single(records.OfType<Record<HeatChangedFacts>>()
			.Where(record => record.Value.Reason == EHeatChangeReason.KillRefund));
	}

	[Fact]
	public void SimulationSpendLeavesLiveHeatUntouched()
	{
		var battle = CreateRogueSimBattle();
		var live = battle.Engine.World.StateOf(PlayerId);
		StateMountTestKit.GrantHeat(live, 70);
		BattleTestFixture.ResetPlayerPlanning(battle);
		var sim = battle.PlayerAgent.Sim;
		Assert.Equal(70, sim.World.StateOf(PlayerId).Heat);

		Assert.True(sim.TryEnqueue(new RoadsWeDontNeedRoadsAction(PlayerId, new Coord(5, 5, 9))));
		Assert.Equal(0, sim.World.StateOf(PlayerId).Heat);
		Assert.Equal(70, live.Heat);
	}

	private static BattleOrchestrator CreateRogueSimBattle()
	{
		var player = Factory.Create(
			ShipInstance.FromCatalog(PlayerId, EType.Rogue),
			ETeam.Player,
			new Coord(5, 5, 5),
			new UserExecutionAgent());
		return BattleTestFixture.BeginSimulation(player, BattleTestFixture.Enemy(new Coord(0, 0, 0)));
	}

	private static (BattleOrchestrator Battle, Unit Player, Unit Enemy) RogueBattle()
	{
		var player = Factory.Create(
			ShipInstance.FromCatalog(PlayerId, EType.Rogue),
			ETeam.Player,
			new Coord(5, 5, 5),
			new UserExecutionAgent());
		var enemy = BattleTestFixture.Enemy(new Coord(5, 7, 5));
		return (BattleTestFixture.BeginSimulation(player, enemy), player, enemy);
	}
}
