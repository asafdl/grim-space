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

public sealed class HeatQuirkTests
{
	[Fact]
	public void IceGears_AppliesHeatGainBonus()
	{
		var spawn = QuirkSpawn(EPilotQuirkId.IceGears);
		var unit = Factory.Create(spawn);
		Assert.Equal(12, (int)System.Math.Round(unit.State.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
	}

	[Fact]
	public void FurnaceCore_AppliesHeatCapacityPenalty()
	{
		var spawn = QuirkSpawn(EPilotQuirkId.FurnaceCore);
		var unit = Factory.Create(spawn);
		var expected = (int)System.Math.Round(
			spawn.Ship.Spec.Heat.EffectiveCapacity
			* (100 - PilotSkillPercents.FurnaceCore.HeatCapacityPenaltyPercent)
			/ 100m,
			MidpointRounding.AwayFromZero);
		Assert.Equal(expected, unit.State.HeatProfile.EffectiveCapacity);
	}

	[Fact]
	public void RadiatorFanatic_AppliesFifteenPercentHeatGainBonus()
	{
		var spawn = QuirkSpawn(EPilotQuirkId.RadiatorFanatic);
		var unit = Factory.Create(spawn);
		Assert.Equal(12, (int)System.Math.Round(unit.State.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
	}

	[Fact]
	public void CloggedVents_AppliesHeatGainReductionMultiplicatively()
	{
		var spawn = QuirkSpawn(EPilotQuirkId.CloggedVents);
		var unit = Factory.Create(spawn);
		Assert.Equal(8, (int)System.Math.Round(unit.State.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
	}

	[Fact]
	public void CloggedVents_StacksHeatGainReductionMultiplicatively()
	{
		var grant = Assert.Single(
			PilotCapabilityGrant.FromQuirks(
				"pilot-a",
				[EPilotQuirkId.CloggedVents],
				id => id == EPilotCapabilityId.HeatGainReduction));
		var spawn = new BattleSpawn
		{
			Ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter),
			Pilot = new PilotBattleSnapshot("pilot-a", [grant, grant]),
			Team = ETeam.Player,
			Faction = EFaction.Player,
			Position = Coord.Zero,
			ExecutionAgent = new UserExecutionAgent(),
		};

		var unit = Factory.Create(spawn);
		Assert.Equal(6, (int)System.Math.Round(unit.State.Maneuverability.HeatPerActionPoint, MidpointRounding.AwayFromZero));
	}

	private static BattleSpawn QuirkSpawn(EPilotQuirkId quirkId)
	{
		const string pilotId = "pilot-a";
		return new BattleSpawn
		{
			Ship = ShipInstance.FromCatalog("fighter-a", EType.Fighter),
			Pilot = new PilotBattleSnapshot(
				pilotId,
				PilotCapabilityGrant.FromQuirks(
					pilotId,
					[quirkId],
					BattlePilotCapabilities.Supports)),
			Team = ETeam.Player,
			Faction = EFaction.Player,
			Position = Coord.Zero,
			ExecutionAgent = new UserExecutionAgent(),
		};
	}
}
