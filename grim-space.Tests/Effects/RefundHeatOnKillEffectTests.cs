using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Effects;

[BattleTestSuite]
public sealed class RefundHeatOnKillEffectTests
{
	[Theory]
	[InlineData(50, 1)]
	[InlineData(500, 0)]
	[InlineData(0, 0)]
	public void ThirstForScrap_NewEnemyKillGrantsStackAndUndoRestoresIt(int hull, int addedStacks)
	{
		var (battle, player, enemy) = CreateBattle();
		using var cleanup = battle;
		var world = battle.Engine.World;
		var runtime = ActorRuntime.From(PilotBattleSnapshot.FromSkills("pilot", [EPilotSkillId.ThirstForScrap]));
		BattleStatusMaterializer.Materialize(world, player.State.Id, runtime);
		player.State.StatusOf<ThirstForScrap>()!.Stacks = 2;
		enemy.State.CurrentHullPoints = hull;
		enemy.State.CurrentShieldPoints.Fill(0);
		var action = new HighVelocityRodAction(player.State.Id, ESpatialOrientation.Forward);
		var records = new List<IRecord>();
		var applied = BattleEffectTestKit.ApplyEffects(
			action,
			world,
			runtime,
			[
				new DamageUnitEffect(
					EImpactCause.HighVelocityRod,
					enemy.State.Id,
					player.State.Position,
					100),
			],
			records);

		Assert.Equal(2 + addedStacks, player.State.StatusOf<ThirstForScrap>()!.Stacks);
		Assert.Equal(addedStacks, records.OfType<Record<ThirstForScrapChangedFacts>>().Count());
		var prepared = BattleEffectTestKit.PrepareDamage(
			action,
			world,
			runtime,
			new DamageUnitEffect(
				EImpactCause.HighVelocityRod,
				enemy.State.Id,
				player.State.Position,
				100));
		Assert.Equal((2 + addedStacks) * 10, prepared.BonusPercent);
		Assert.Empty(world.ActivationRoundLists.EntriesFor(player.State.Id));

		ExecutionHelper.UndoEffects(applied, action, world, runtime);

		Assert.Equal(2, player.State.StatusOf<ThirstForScrap>()!.Stacks);
		Assert.Equal(hull, enemy.State.CurrentHullPoints);
	}

	[Theory]
	[InlineData(50, true)]
	[InlineData(500, false)]
	[InlineData(0, false)]
	public void ResetsOnlyOnNewKillAndUndoRestoresCooldownAndDamage(int hull, bool resets)
	{
		var (battle, player, enemy) = CreateBattle();
		enemy.State.CurrentHullPoints = hull;
		enemy.State.CurrentShieldPoints.Fill(0);
		var mount = player.State.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		player.State.MountRuntimeFor(mount).PendingHeatRefund = 3;
		var action = new HighVelocityRodAction(player.State.Id, ESpatialOrientation.Forward);
		var runtime = battle.Engine.ActorRuntimes.For(player.State.Id);
		var records = new List<IRecord>();
		var applied = BattleEffectTestKit.ApplyEffects(
			action,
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

		Assert.Equal(resets ? 0 : 3, player.State.PendingHeatRefund(mount));
		Assert.Equal(
			resets ? 1 : 0,
			records.OfType<Record<HeatChangedFacts>>()
				.Count(record => record.Value.Reason == EHeatChangeReason.KillRefund));
		var lethalImpacts = records.OfType<Record<ImpactFacts>>()
			.Where(record => record.Value.IsLethal).ToArray();
		Assert.Equal(resets ? 1 : 0, lethalImpacts.Length);
		if (resets)
		{
			Assert.Equal(player.State.Id, lethalImpacts[0].Value.SourceId);
			Assert.Equal(enemy.State.Id, lethalImpacts[0].Value.TargetId);
		}
		ExecutionHelper.UndoEffects(applied, action, battle.Engine.World, runtime);
		Assert.Equal(3, player.State.PendingHeatRefund(mount));
		Assert.Equal(hull, enemy.State.CurrentHullPoints);
	}

	[Fact]
	public void NonOptedInCooldownIsUnchanged()
	{
		var (battle, player, enemy) = CreateBattle(EType.Fighter);
		enemy.State.CurrentHullPoints = 50;
		enemy.State.CurrentShieldPoints.Fill(0);
		var mount = player.State.FindInstalled(EAbilityKind.VoidBombLauncher)!.Mount;
		player.State.MountRuntimeFor(mount).PendingHeatRefund = 3;
		var records = new List<IRecord>();
		BattleEffectTestKit.ApplyEffects(
			new LightningCannonAction(player.State.Id),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(player.State.Id),
			[
				new DamageUnitEffect(
					EImpactCause.LightningCannonBurst,
					enemy.State.Id,
					player.State.Position,
					100),
			],
			records);

		Assert.False(enemy.State.IsAlive);
		Assert.Equal(3, player.State.PendingHeatRefund(mount));
		Assert.Empty(records.OfType<Record<HeatChangedFacts>>()
			.Where(record => record.Value.Reason == EHeatChangeReason.KillRefund));
		Assert.True(Assert.Single(records.OfType<Record<ImpactFacts>>()).Value.IsLethal);
	}

	[Fact]
	public void OwnedChildKillRefundsOwnerHeat()
	{
		var (battle, player, enemy) = CreateBattle();
		var mount = player.State.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		player.State.MountRuntimeFor(mount).PendingHeatRefund = 2;
		enemy.State.ParentId = player.State.Id;
		enemy.State.CurrentShieldPoints.Fill(0);
		var records = new List<IRecord>();
		BattleEffectTestKit.ApplyEffects(
			new DetonateAction(enemy.State.Id),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(enemy.State.Id),
			[
				new DamageUnitEffect(
					EImpactCause.VoidBombBlast,
					enemy.State.Id,
					enemy.State.Position,
					1000),
			],
			records);

		Assert.Equal(0, player.State.PendingHeatRefund(mount));
		Assert.Equal(
			player.State.Id,
			Assert.Single(records.OfType<Record<HeatChangedFacts>>()
				.Where(record => record.Value.Reason == EHeatChangeReason.KillRefund)).Value.ActorId);
	}

	[Fact]
	public void KillRefundFactUpdatesReplayWithoutChangingLiveState()
	{
		var (_, player, _) = CreateBattle();
		var mount = player.State.FindInstalled(EAbilityKind.RoadsWeDontNeedRoads)!.Mount;
		player.State.MountRuntimeFor(mount).PendingHeatRefund = 3;
		var replay = new ReplayState(new Dictionary<string, State> { [player.State.Id] = player.State.Clone() });

		replay.ApplyHeat(new HeatChangedFacts(
			player.State.Id,
			Heat: 3,
			Overdrive: false,
			Overheat: false,
			EHeatChangeReason.KillRefund,
			mount,
			Delta: 3,
			PendingHeatRefund: 0));

		Assert.Equal(0, replay.StateOf(player.State.Id).PendingHeatRefund(mount));
		Assert.Equal(3, replay.StateOf(player.State.Id).Heat);
		Assert.Equal(3, player.State.PendingHeatRefund(mount));
		Assert.Equal(0, player.State.Heat);
	}

	[Fact]
	public void OnlyJumpSpecOptsIntoKillHeatRefund()
	{
		var abilities = Enum.GetValues<EAbilityKind>()
			.Select(AbilitySpec.BaselineFor)
			.OfType<AbilitySpec>();

		Assert.IsType<RoadsWeDontNeedRoadsSpec>(
			Assert.Single(abilities, ability => ability.RefundsHeatOnKill));
	}

	private static (BattleOrchestrator Battle, Unit Player, Unit Enemy) CreateBattle(EType chassis = EType.Rogue)
	{
		var player = Factory.Create(
			ShipInstance.FromCatalog("player", chassis), ETeam.Player,
			new Coord(5, 5, 5), new UserExecutionAgent());
		var enemy = BattleTestFixture.Enemy(new Coord(5, 7, 5));
		return (BattleTestFixture.BeginSimulation(player, enemy), player, enemy);
	}
}
