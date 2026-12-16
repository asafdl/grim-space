using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Components;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;

namespace GrimSpace.Tests.Ui;

[BattleTestSuite]
public sealed class BattleStatusDisplayTests
{
	[Fact]
	public void NoStatusesProducesNoIcons()
	{
		var unit = Capture(CreateState());

		Assert.Empty(BattleStatusDisplay.Capture(unit));
		Assert.Empty(BattleStatusDisplay.Capture(unit with { Statuses = null }));
	}

	[Fact]
	public void ReactiveShieldsCounterIsCapturedAndRoundTripsWithoutSharingState()
	{
		var state = CreateState();
		state.Statuses.Add(BattleStatusMaterializer.Create(EPilotCapabilityId.ReactiveShields));
		state.StatusOf<ReactiveShields>()!.Stacks = 3;

		var unit = Capture(state);
		state.StatusOf<ReactiveShields>()!.Stacks = 0;
		state.Statuses.Clear();

		var display = Assert.Single(BattleStatusDisplay.Capture(unit));
		Assert.Equal(3, display.StackCount);
		Assert.Equal(nameof(ReactiveShields), display.Key);
		Assert.Equal(3, unit.ToState().StatusOf<ReactiveShields>()!.Stacks);
		Assert.Single(unit.ToState().Statuses);
	}

	[Fact]
	public void ReactiveShieldsShowsZeroAfterResetRatherThanInventingOneStack()
	{
		var state = CreateState();
		state.Statuses.Add(BattleStatusMaterializer.Create(EPilotCapabilityId.ReactiveShields));

		Assert.Equal(0, Assert.Single(BattleStatusDisplay.Capture(Capture(state))).StackCount);
	}

	[Fact]
	public void TemporaryShieldGrantsShareAnIconWithActualGrantCountAndRemainingShields()
	{
		var state = CreateState();
		TemporaryShields.GrantPerFace(state, "first", 10);
		TemporaryShields.GrantPerFace(state, "second", 20);
		TemporaryShields.AbsorbOnFace(state, ESpatialOrientation.Forward, 12);
		var unit = Capture(state);
		TemporaryShields.AbsorbOnFace(state, ESpatialOrientation.Forward, 18);

		var display = Assert.Single(BattleStatusDisplay.Capture(unit));
		Assert.Equal(nameof(TemporaryShieldGrantStatus), display.Key);
		Assert.Equal(2, display.StackCount);
		Assert.Contains("18", display.Tooltip.Details);
		Assert.Contains("30", display.Tooltip.Details);
	}

	[Fact]
	public void BraceShowsChosenFaceAndPendingDamageWithoutAStackCounter()
	{
		var state = CreateState();
		state.Statuses.Add(ShieldBrace.CreateStatus(
			state.Id, ESpatialOrientation.Port, new FaceShieldPoints(), 42));

		var display = Assert.Single(BattleStatusDisplay.Capture(Capture(state)));

		Assert.Null(display.StackCount);
		Assert.Equal(nameof(ShieldBraceStatus), display.Key);
		Assert.Contains("42", display.Tooltip.Details);
	}

	[Fact]
	public void OverdriveUsesTheDisplayedShipsDamageBonusAndOverheatIsADebuff()
	{
		var state = CreateState();
		state.Heat = state.HeatProfile.EffectiveCapacity;
		state.Overdrive = true;

		var overdrive = Assert.Single(BattleStatusDisplay.Capture(Capture(state)));
		Assert.Contains($"{state.Loadout.OverdriveDamageBonusPercent}", overdrive.Tooltip.Body);
		Assert.Equal(EStatusPolarity.Buff, overdrive.Polarity);
		Assert.Null(overdrive.StackCount);

		state.Overdrive = false;
		state.Heat = 0;
		state.Overheat = true;
		var overheat = Assert.Single(BattleStatusDisplay.Capture(Capture(state)));
		Assert.Equal("Overheat", overheat.Key);
		Assert.Equal(EStatusPolarity.Debuff, overheat.Polarity);
		Assert.Null(overheat.StackCount);
	}

	[Theory]
	[InlineData(EPilotCapabilityId.ScrapDroneSwarmDamageBonus)]
	[InlineData(EPilotCapabilityId.HealingSkillRangeBonus)]
	[InlineData(EPilotCapabilityId.LightningShieldDamageBonus)]
	[InlineData(EPilotCapabilityId.AdjacentDamageBonus)]
	[InlineData(EPilotCapabilityId.ReinforcedHull)]
	[InlineData(EPilotCapabilityId.InTheFray)]
	[InlineData(EPilotCapabilityId.ReactiveShields)]
	[InlineData(EPilotCapabilityId.StationaryDamageDeflection)]
	[InlineData(EPilotCapabilityId.ShieldDynamo)]
	[InlineData(EPilotCapabilityId.ThirstForScrap)]
	[InlineData(EPilotCapabilityId.YouLittleRat)]
	[InlineData(EPilotCapabilityId.NothingButMetal)]
	[InlineData(EPilotCapabilityId.SpawnedUnitDamageBonus)]
	[InlineData(EPilotCapabilityId.OneWithTheVoid)]
	[InlineData(EPilotCapabilityId.OutgoingDamageBonus)]
	[InlineData(EPilotCapabilityId.PirateDamageBonus)]
	[InlineData(EPilotCapabilityId.HealBonus)]
	[InlineData(EPilotCapabilityId.HealPenalty)]
	[InlineData(EPilotCapabilityId.IncreasedHullDamageTaken)]
	[InlineData(EPilotCapabilityId.SpawnedAllyDamageBonus)]
	[InlineData(EPilotCapabilityId.DamageResistance)]
	public void EveryInstalledPassiveHasAnIconAndEffectDescription(EPilotCapabilityId capability)
	{
		var state = CreateState();
		state.Statuses.Add(BattleStatusMaterializer.Create(capability));

		var display = Assert.Single(BattleStatusDisplay.Capture(Capture(state)));

		Assert.False(string.IsNullOrWhiteSpace(display.Tooltip.Body));
		Assert.False(string.IsNullOrWhiteSpace(display.IconName));
	}

	[Fact]
	public void ProtectionDroneDisplaysItsActualDamageReduction()
	{
		var state = CreateState();
		state.Statuses.Add(new ProtectionDroneBuff(72));

		Assert.Contains("28", Assert.Single(BattleStatusDisplay.Capture(Capture(state))).Tooltip.Body);
	}

	[Theory]
	[InlineData(0, "0")]
	[InlineData(3, "30")]
	public void ThirstForScrapDisplaysCapturedStacksAndDamageBonus(int stacks, string bonus)
	{
		var state = CreateState();
		state.Statuses.Add(BattleStatusMaterializer.Create(EPilotCapabilityId.ThirstForScrap));
		state.StatusOf<ThirstForScrap>()!.Stacks = stacks;
		var unit = Capture(state);
		state.StatusOf<ThirstForScrap>()!.Stacks = 99;

		var display = Assert.Single(BattleStatusDisplay.Capture(unit));

		Assert.Equal(stacks, display.StackCount);
		Assert.Equal("Damage", display.IconName);
		Assert.Contains(bonus, display.Tooltip.Details);
		Assert.Equal(stacks, unit.ToState().StatusOf<ThirstForScrap>()!.Stacks);
	}

	[Fact]
	public void IconsFollowTheSuppliedShipRatherThanThePlayer()
	{
		var player = CreateState();
		var enemy = BattleTestFixture.Enemy(new Coord(5, 5, 7)).State;
		enemy.Overheat = true;

		Assert.Empty(BattleStatusDisplay.Capture(Capture(player)));
		Assert.Equal("Overheat", Assert.Single(BattleStatusDisplay.Capture(Capture(enemy))).Key);
	}

	[Fact]
	public void UnknownStatusesFailExplicitly()
	{
		var state = CreateState();
		state.Statuses.Add(new UnknownStatus());

		Assert.Throws<InvalidDataException>(() => BattleStatusDisplay.Capture(Capture(state)));
	}

	private static State CreateState() => BattleTestFixture.Player(new Coord(5, 5, 5)).State;

	private static UnitDisplayState Capture(State state) => UnitDisplayState.Capture(state, new ActorRuntime());

	private sealed class UnknownStatus : BattleStatus
	{
		public override EStatusPolarity Polarity => EStatusPolarity.Buff;
	}
}
