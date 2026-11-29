using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.PilotCapabilities;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.Factions;

namespace GrimSpace.Tests.PilotCapabilities;

public sealed class PodRacerHeatGainTests
{
	[Fact]
	public void CreateBattleUnit_AppliesHeatGainReductionMultiplicatively()
	{
		var pilotId = "pilot-a";
		var spawn = new BattleSpawn
		{
			Ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter),
			Pilot = new PilotBattleSnapshot(
				pilotId,
				PilotCapabilityGrant.FromBackground(
					pilotId,
					EPilotBackgroundId.PodRacer,
					BattlePilotCapabilities.Supports)),
			Team = ETeam.Player,
			Faction = EFaction.Player,
			Position = Coord.Zero,
			ExecutionAgent = new UserExecutionAgent(),
		};

		var unit = Factory.Create(spawn);
		Assert.Equal(8, (int)System.Math.Round(unit.State.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
		Assert.Equal(16, (int)System.Math.Round(unit.State.HeatProfile.PilotAbilityHeatCost, MidpointRounding.AwayFromZero));
		Assert.Equal(20m, spawn.Ship.Spec.Heat.PilotAbilityHeatCost);
	}

	[Fact]
	public void CreateBattleUnit_StacksHeatGainReductionMultiplicatively()
	{
		var pilotId = "pilot-a";
		var grant = Assert.Single(
			PilotCapabilityGrant.FromBackground(
				pilotId,
				EPilotBackgroundId.PodRacer,
				BattlePilotCapabilities.Supports));
		var spawn = new BattleSpawn
		{
			Ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter),
			Pilot = new PilotBattleSnapshot(pilotId, [grant, grant]),
			Team = ETeam.Player,
			Faction = EFaction.Player,
			Position = Coord.Zero,
			ExecutionAgent = new UserExecutionAgent(),
		};

		var unit = Factory.Create(spawn);
		Assert.Equal(6, (int)System.Math.Round(unit.State.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
		Assert.Equal(13, (int)System.Math.Round(unit.State.HeatProfile.PilotAbilityHeatCost, MidpointRounding.AwayFromZero));
	}
}
