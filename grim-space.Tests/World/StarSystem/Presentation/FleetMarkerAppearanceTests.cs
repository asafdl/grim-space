using GrimSpace.World.StarSystem.Presentation.Map;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.Tests.World.StarSystem.Presentation;

[StarSystemTestSuite]
public sealed class FleetMarkerAppearanceTests(StarMapFixture maps)
{
	[Fact]
	public void Resolve_DistinguishesPatrolsFromComplianceVesselsAndCargoShuttles()
	{
		var fleets = maps.Template(42).FleetRegistry.All.Select(fleet => fleet.State).ToArray();
		var patrol = fleets.First(fleet => fleet.RoutePatrol is not null);
		var compliance = fleets.First(fleet => fleet.Type == EType.ComplianceVessel && fleet.RoutePatrol is null);
		var shuttle = fleets.First(fleet => fleet.Type == EType.CargoShuttle);

		var appearance = FleetMarkerGraphics.Resolve(patrol, blackMarketMeeting: false);
		Assert.Equal(new FleetMarkerAppearance(FleetMarkerRole.Patrol, FleetMarkerPalette.Optimality), appearance);
		Assert.Equal(FleetMarkerRole.Compliance, FleetMarkerGraphics.Resolve(compliance, blackMarketMeeting: false).Role);
		Assert.Equal(FleetMarkerRole.Shuttle, FleetMarkerGraphics.Resolve(shuttle, blackMarketMeeting: false).Role);
	}
}
