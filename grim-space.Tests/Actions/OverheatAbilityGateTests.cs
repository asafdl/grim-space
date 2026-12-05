using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class OverheatAbilityGateTests
{
	private const string PlayerId = "player";

	[Fact]
	public void Overheat_AllowsScrapDroneAbility()
	{
		var battle = BattleTestFixture.BeginScrapSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		EnterOverheat(state);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var mountedOn = state.FindInstalled(EAbilityKind.ScrapDroneSwarm)!.MountedOn;
		var action = new ScrapDroneSwarmAction(PlayerId, mountedOn);

		Assert.True(ScrapDroneSwarmDef.Instance.IsLegal(action, battle.Engine.World, runtime));
	}

	[Fact]
	public void Overheat_AllowsMovement()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		EnterOverheat(state);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var action = MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward);

		Assert.True(MoveDef.Instance.IsLegal(action, battle.Engine.World, runtime));
	}

	[Fact]
	public void Overheat_AllowsLightningAbility()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		EnterOverheat(state);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var action = new LightningCannonAction(PlayerId, ESpatialOrientation.Forward);

		Assert.True(LightningCannonDef.Instance.IsLegal(action, battle.Engine.World, runtime));
	}

	[Fact]
	public void OverheatCombatTurn_AllowsMovePrimaryAndShieldsWithoutGainingHeat()
	{
		var player = Factory.Create(
			ShipInstance.FromCatalog(PlayerId, EType.Fighter),
			ETeam.Player,
			new Coord(5, 5, 5),
			BattleAgentFactory.Create(EBattleAgentKind.Player));
		var enemy = BattleTestFixture.Enemy(new Coord(5, 5, 8));
		var pilots = new Dictionary<string, PilotBattleSnapshot?>(StringComparer.Ordinal)
		{
			[PlayerId] = PilotBattleSnapshot.FromSkills("pilot", [EPilotSkillId.ShieldsUp]),
		};
		var battle = BattleTestFixture.BeginSimulation(player, enemy, pilotsByActorId: pilots);
		var world = battle.Engine.World;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var state = world.StateOf(PlayerId);

		new HeatChangeEffect(state.HeatProfile.EffectiveCapacity).Apply(world, runtime, PlayerId);
		Assert.True(state.Overdrive);
		battle.Engine.AdvanceTick();
		Assert.True(state.Overheat);
		Assert.Equal(0, state.Heat);

		var apBefore = state.CurrentActionPoints;
		Assert.True(BattleTestApply.TryApplyOne(
			MoveDef.Instance.Bind(PlayerId, ESpatialOrientation.Forward),
			world,
			runtime,
			PlayerId));
		Assert.Equal(0, state.Heat);
		Assert.True(state.Overheat);
		Assert.True(state.CurrentActionPoints < apBefore);

		var usesBefore = state.MountRuntimeFor(
			state.FindInstalled(EAbilityKind.LightningCannon)!.Mount).UsesRemaining;
		Assert.True(BattleTestApply.TryApplyOne(
			new LightningCannonAction(PlayerId, ESpatialOrientation.Forward),
			world,
			runtime,
			PlayerId));
		Assert.Equal(0, state.Heat);
		Assert.True(state.Overheat);
		Assert.Equal(usesBefore - 1, state.MountRuntimeFor(
			state.FindInstalled(EAbilityKind.LightningCannon)!.Mount).UsesRemaining);

		Assert.True(ShieldsUpDef.Instance.IsLegal(new ShieldsUpAction(PlayerId), world, runtime));
		Assert.True(BattleTestApply.TryApplyOne(
			new ShieldsUpAction(PlayerId),
			world,
			runtime,
			PlayerId));
		Assert.Equal(0, state.Heat);
		Assert.True(state.Overheat);
		Assert.True(state.ShieldsUpUsedThisTurn);

		battle.Engine.AdvanceTick();
		Assert.False(state.Overheat);
		Assert.Equal(0, state.Heat);
	}

	private static void EnterOverheat(State state)
	{
		state.Heat = 0;
		state.Overheat = true;
	}
}
