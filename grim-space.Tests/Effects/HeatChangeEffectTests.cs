using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.Statuses;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Heat;

namespace GrimSpace.Tests.Effects;

[BattleTestSuite]
public sealed class HeatChangeEffectTests
{
	private const string PlayerId = "player";

	[Fact]
	public void ApplyAddsHeatAndUndoRestoresHeatAndOverdriveAndCancelsScheduledOverheat()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.Heat = 90;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var effect = new HeatChangeEffect(20);

		effect.Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(100, state.Heat);
		Assert.True(state.Overdrive);
		Assert.True(battle.Engine.World.Timeline.ContainsPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));

		effect.Undo(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(90, state.Heat);
		Assert.False(state.Overdrive);
		Assert.False(battle.Engine.World.Timeline.ContainsPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));
	}

	[Fact]
	public void ApplyCapsAtCapacityAndDiscardsOverflow()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.Heat = 95;
		state.Overdrive = true;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);

		new HeatChangeEffect(50).Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(100, state.Heat);
		Assert.True(state.Overdrive);
	}

	[Fact]
	public void ApplyIsNoOpWhenOverheat()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.Heat = 0;
		state.Overheat = true;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);

		new HeatChangeEffect(20).Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(0, state.Heat);
		Assert.False(state.Overdrive);
	}

	[Fact]
	public void CoolingBelowCapacity_ClearsOverdriveAndCancelsPendingEnter()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		new HeatChangeEffect(state.HeatProfile.EffectiveCapacity).Apply(battle.Engine.World, runtime, PlayerId);
		Assert.True(state.Overdrive);
		Assert.True(battle.Engine.World.Timeline.ContainsPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));

		new HeatChangeEffect(-20).Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(80, state.Heat);
		Assert.False(state.Overdrive);
		Assert.False(battle.Engine.World.Timeline.ContainsPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));
	}

	[Fact]
	public void CoolingThenRefill_ReschedulesSingleEnterTransition()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var capacity = state.HeatProfile.EffectiveCapacity;
		new HeatChangeEffect(capacity).Apply(battle.Engine.World, runtime, PlayerId);
		new HeatChangeEffect(-20).Apply(battle.Engine.World, runtime, PlayerId);
		new HeatChangeEffect(20).Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(capacity, state.Heat);
		Assert.True(state.Overdrive);
		Assert.Equal(1, battle.Engine.World.Timeline.CountPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));
	}

	[Fact]
	public void UndoCooling_RestoresOverdriveAndPendingEnter()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		new HeatChangeEffect(state.HeatProfile.EffectiveCapacity).Apply(battle.Engine.World, runtime, PlayerId);
		var cool = new HeatChangeEffect(-20);
		cool.Apply(battle.Engine.World, runtime, PlayerId);

		cool.Undo(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(100, state.Heat);
		Assert.True(state.Overdrive);
		Assert.Equal(1, battle.Engine.World.Timeline.CountPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));
	}

	[Fact]
	public void UndoRefillAfterCooling_RestoresCooledStateWithoutDuplicateTransition()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		new HeatChangeEffect(state.HeatProfile.EffectiveCapacity).Apply(battle.Engine.World, runtime, PlayerId);
		new HeatChangeEffect(-20).Apply(battle.Engine.World, runtime, PlayerId);
		var refill = new HeatChangeEffect(20);
		refill.Apply(battle.Engine.World, runtime, PlayerId);

		refill.Undo(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(80, state.Heat);
		Assert.False(state.Overdrive);
		Assert.Equal(0, battle.Engine.World.Timeline.CountPending(
			action => action is EnterOverheatAction enter && enter.ActorId == PlayerId));
	}

	[Fact]
	public void ApplyIsNoOpWhenProfileDoesNotParticipate()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.HeatProfile = HeatSpec.None;
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);

		new HeatChangeEffect(20).Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(0, state.Heat);
		Assert.False(state.Overdrive);
	}

	[Fact]
	public void ApplyUsesAlreadyResolvedHeatAmount()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.HeatProfile = new HeatSpec(100, 20, 40m);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);

		new HeatChangeEffect(HeatChangeEffect.PerApSpent).Apply(battle.Engine.World, runtime, PlayerId);

		Assert.Equal(HeatChangeEffect.PerApSpent, state.Heat);
	}

	[Fact]
	public void CoreAndPilotMultipliersApplyBeforeRoundingAndUndoRestoresHeat()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var effect = new HeatChangeEffect(2.5m);
		var replay = new ReplayState(new Dictionary<string, GrimSpace.Battle.Units.State> { [PlayerId] = state });

		var facts = Assert.IsType<Record<HeatChangedFacts>>(
			Assert.Single(effect.Apply(battle.Engine.World, runtime, PlayerId))).Value;
		Assert.Equal(3, state.Heat);
		effect.Undo(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(0, state.Heat);
		replay.ApplyHeat(facts);
		Assert.Equal(3, replay.StateOf(PlayerId).Heat);
	}

	[Fact]
	public void PilotSkillHeatIgnoresChassisAbilityMultiplier()
	{
		var battle = BattleTestFixture.BeginSimulation(new Coord(5, 5, 5));
		var state = battle.Engine.World.StateOf(PlayerId);
		state.Loadout = state.Loadout with
		{
			InstalledAbilities = state.Loadout.InstalledAbilities.Select(a =>
				new InstalledAbility(a.Kind, a.MountedOn, a.DamageUpgradeTier, a.RangeUpgradeTier,
					[new CoreModifier(ECoreModifierKind.AbilityHeatGainPercent, -50)])).ToArray(),
		};
		state.HeatProfile = new HeatSpec(100, 20, 30m);
		var runtime = battle.Engine.ActorRuntimes.For(PlayerId);
		var effect = Assert.IsType<HeatChangeEffect>(
			ShieldsUpDef.Instance.Resolve(new ShieldsUpAction(PlayerId), battle.Engine.World, runtime)[0]);

		effect.Apply(battle.Engine.World, runtime, PlayerId);
		Assert.Equal(30, state.Heat);
	}
}
