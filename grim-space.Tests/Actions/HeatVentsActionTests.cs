using GrimSpace.Battle;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Actions;

[BattleTestSuite]
public sealed class HeatVentsActionTests
{
	private const string PlayerId = "player";

	[Fact]
	public void HeatVents_IsLegalWhenReady()
	{
		var (_, battle) = PlayerWithHeatVentsBattle();
		var simState = battle.PlayerAgent.Sim.World.StateOf(PlayerId);
		simState.Heat = 50;
		simState.CurrentActionPoints = PilotSkillPercents.HeatVents.ApCost;

		var legal = Capabilities.LegalCapabilities(battle.PlayerAgent.Sim, PlayerId);

		Assert.Contains(legal, action => action is HeatVentsAction);
	}

	[Fact]
	public void HeatVents_GainsHeatSpendsApAndMarksUsed()
	{
		var (player, battle) = PlayerWithHeatVentsBattle();
		player.State.Heat = 30;
		player.State.CurrentActionPoints = 4;

		BattleTestApply.TryApplyOne(
			HeatVentsDef.Instance.Bind(PlayerId),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId),
			PlayerId);

		Assert.Equal(30 + PilotSkillPercents.HeatVents.HeatGained, player.State.Heat);
		Assert.Equal(4 - PilotSkillPercents.HeatVents.ApCost, player.State.CurrentActionPoints);
		Assert.True(player.State.HeatVentsUsedThisTurn);
		Assert.True(battle.Engine.World.Timeline.ContainsPending(
			action => action is ResetHeatVentsUsedThisTurnAction reset
				&& reset.ActorId == PlayerId));
	}

	[Fact]
	public void HeatVents_IsLegalAtZeroHeat()
	{
		var (player, battle) = PlayerWithHeatVentsBattle();
		player.State.Heat = 0;
		player.State.CurrentActionPoints = PilotSkillPercents.HeatVents.ApCost;

		Assert.True(HeatVentsDef.Instance.IsLegal(
			HeatVentsDef.Instance.Bind(PlayerId),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId)));
	}

	[Fact]
	public void HeatVents_IllegalWithoutApOrAfterUse()
	{
		var (player, battle) = PlayerWithHeatVentsBattle();
		var action = HeatVentsDef.Instance.Bind(PlayerId);
		var world = battle.Engine.World;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);

		player.State.Heat = 40;
		player.State.CurrentActionPoints = 0;
		Assert.False(HeatVentsDef.Instance.IsLegal(action, world, runtime));

		player.State.CurrentActionPoints = PilotSkillPercents.HeatVents.ApCost;
		Assert.True(HeatVentsDef.Instance.IsLegal(action, world, runtime));

		player.State.HeatVentsUsedThisTurn = true;
		Assert.False(HeatVentsDef.Instance.IsLegal(action, world, runtime));
	}

	[Fact]
	public void HeatVents_IllegalDuringOverheat()
	{
		var (player, battle) = PlayerWithHeatVentsBattle();
		player.State.Heat = 0;
		player.State.CurrentActionPoints = PilotSkillPercents.HeatVents.ApCost;
		player.State.Overheat = true;

		Assert.False(HeatVentsDef.Instance.IsLegal(
			HeatVentsDef.Instance.Bind(PlayerId),
			battle.Engine.World,
			battle.Engine.ActorRuntimes.For(PlayerId)));
	}

	[Fact]
	public void HeatVents_NearCapacity_EntersOverdrive()
	{
		var (player, battle) = PlayerWithHeatVentsBattle();
		var world = battle.Engine.World;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		player.State.CurrentActionPoints = PilotSkillPercents.HeatVents.ApCost;
		player.State.Heat = player.State.HeatProfile.EffectiveCapacity - 10;

		Assert.True(BattleTestApply.TryApplyOne(
			HeatVentsDef.Instance.Bind(PlayerId),
			world,
			runtime,
			PlayerId));

		Assert.True(player.State.Overdrive);
		Assert.Equal(player.State.HeatProfile.EffectiveCapacity, player.State.Heat);
		Assert.True(world.Timeline.ContainsPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));
	}

	[Fact]
	public void AbilityDefsFor_IncludesHeatVentsWhenEquipped()
	{
		var (player, battle) = PlayerWithHeatVentsBattle();

		var defs = Capabilities.AbilityDefsFor(
			player.State,
			battle.Engine.ActorRuntimes.For(player.State.Id));

		Assert.Contains(HeatVentsDef.Instance, defs);
	}

	private static (Unit Player, BattleOrchestrator Battle) PlayerWithHeatVentsBattle()
	{
		var player = Factory.Create(
			ShipInstance.FromCatalog(PlayerId, EType.Fighter),
			ETeam.Player,
			new Coord(5, 5, 5),
			BattleAgentFactory.Create(EBattleAgentKind.Player));
		var enemy = BattleTestFixture.Enemy(new Coord(0, 0, 0));
		var pilots = new Dictionary<string, PilotBattleSnapshot?>(StringComparer.Ordinal)
		{
			[player.State.Id] = PilotBattleSnapshot.FromSkills(
				"pilot",
				[EPilotSkillId.HeatVents]),
		};
		var battle = BattleTestFixture.BeginSimulation(player, enemy, pilotsByActorId: pilots);
		return (player, battle);
	}
}
