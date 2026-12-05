using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Specs;

namespace GrimSpace.Tests.Units;

[BattleTestSuite]
public sealed class CapabilitiesDiscoveryTests
{
	[Fact]
	public void FighterWithoutLightningCannon_DoesNotDiscoverLightningCannon()
	{
		var installed = ShipCatalog.NewRunLoadoutFor(EType.Fighter).InstalledAbilities
			.Where(ability => ability.Spec.Kind != EAbilityKind.LightningCannon)
			.ToArray();
		var loadout = ShipLoadout.Create(
			FighterSpec.Instance,
			2,
			ShipCatalog.NewRunLoadoutFor(EType.Fighter).BaseShieldPoints,
			installed);
		var ship = ShipInstance.FromSpec("fighter-a", FighterSpec.Instance, loadout);
		var origin = new Coord(5, 5, 5);
		var player = Factory.Create(ship, ETeam.Player, origin, new UserExecutionAgent());
		var enemy = BattleTestFixture.Enemy(origin + Coord.Forward * 6);
		var battle = BattleTestFixture.BeginSimulation(player, enemy);
		StateMountTestKit.FundAbility(battle.Engine.World.StateOf(player.State.Id), EAbilityKind.VoidBombLauncher);
		BattleTestFixture.ResetPlayerPlanning(battle);

		var legal = Capabilities.LegalCapabilities(battle.PlayerAgent.Sim, player.State.Id);

		Assert.DoesNotContain(legal, action => action is LightningCannonAction);
		Assert.Contains(legal, action => action is VoidBombAction);
	}

	[Fact]
	public void DefForKind_ThrowsForUnmappedKind()
	{
		var kind = unchecked((EAbilityKind)(-1));

		Assert.Throws<InvalidOperationException>(() => Capabilities.DefForKind(kind));
	}
}
