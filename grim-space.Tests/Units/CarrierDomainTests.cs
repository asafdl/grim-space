using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Units;

[BattleTestSuite]
public sealed class CarrierDomainTests
{
	[Fact]
	public void CarrierStatsAreConfigured()
	{
		var maneuverability = ShipCatalog.SpecFor(EType.Carrier).Maneuverability;
		var configuration = ShipCatalog.NewRunLoadoutFor(EType.Carrier);
		Assert.Equal(3, maneuverability.BaseActionPoints);
		Assert.Equal((2 * 100), configuration.BaseHullPoints);
		Assert.Equal((2 * 100), configuration.BaseShieldPoints.MaxOnAnyFace);
		Assert.Equal(0, CatalogExpectations.UsesPerTurn(EType.Carrier, EAbilityKind.ScrapDroneSwarm));
		Assert.Equal(1, CatalogExpectations.UsesPerTurn(EType.Carrier, EAbilityKind.LightningCannon));
	}

	[Fact]
	public void CarrierAbilitiesIncludeLightningCannonAndSpawnRepurposedMiner()
	{
		var abilities = Capabilities.AbilitiesFor(EType.Carrier);

		Assert.Contains(abilities, def => def is LightningCannonDef);
		Assert.Contains(abilities, def => def is SpawnRepurposedMinerDef);
		Assert.DoesNotContain(abilities, def => def is ScrapDroneSwarmDef);
	}

	[Fact]
	public void SpawnRepurposedMinerChargesShowOneWhenReady()
	{
		var unit = UnitDisplayState.Capture(
			State.FromShipInstance(
				ShipInstance.FromCatalog("carrier", EType.Carrier),
				new Coord(5, 5, 5)),
			GrimSpace.Battle.Runtime.ActorRuntime.From(null));

		var ready = AbilityHudCatalog.BuildState(
			AbilityHudCatalog.ForUnit(EType.Carrier)[1],
			unit with { Heat = CatalogExpectations.DefaultMinerBaySpec().HeatCost },
			new AbilityLegality(WeaponPeek.Empty, SpawnRepurposedMiner: true, Detonate: false, ShieldsUp: false, OverchargeEngines: false, Brace: false));
		var cooling = AbilityHudCatalog.BuildState(
			AbilityHudCatalog.ForUnit(EType.Carrier)[1],
			unit with { Heat = 0 },
			new AbilityLegality(WeaponPeek.Empty, SpawnRepurposedMiner: true, Detonate: false, ShieldsUp: false, OverchargeEngines: false, Brace: false));
		var funded = AbilityHudCatalog.BuildState(
			AbilityHudCatalog.ForUnit(EType.Carrier)[1],
			unit with { Heat = CatalogExpectations.DefaultMinerBaySpec().HeatCost },
			new AbilityLegality(WeaponPeek.Empty, SpawnRepurposedMiner: true, Detonate: false, ShieldsUp: false, OverchargeEngines: false, Brace: false));

		Assert.Equal("1/1 · -60", ready.Charges);
		Assert.Equal(0, ready.CooldownRemaining);
		Assert.True(ready.Enabled);
		Assert.Equal("0/1 · -60", cooling.Charges);
		Assert.Equal("1/1 · -60", funded.Charges);
		Assert.True(funded.Enabled);
	}
}
