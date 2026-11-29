using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Run.Persistence;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.PilotCapabilities;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Effects;

public sealed class PilotHireCommittedEffect(PilotHireCommitted hire, string pilotId, string shipId) : IEffect<StarMap, ActorRuntime>
{
	private Fleet? _previousFleet;
	private PilotIdentityAllocatorDto? _previousIdentity;
	private IReadOnlyList<PilotCapabilityGrant>? _previousCapabilities;

	internal static bool CanApply(
		StarMap world, string actorId, string pilotId, string shipId, PilotRecruitProfile profile) =>
		actorId == GrimSpace.Run.State.PlayerFleetUnitId
		&& !string.IsNullOrWhiteSpace(pilotId)
		&& !string.IsNullOrWhiteSpace(shipId)
		&& world.ItemInventory is { } inventory
		&& !inventory.TryGetItem(shipId, out _)
		&& world.PilotRegistry is { CanRegister: true } roster
		&& !roster.TryGet(pilotId, out _)
		&& !roster.TryGetForShip(shipId, out _)
		&& world.PilotIdentity is not null
		&& world.FleetRegistry.TryGet(actorId, out _)
		&& !world.FleetRegistry.TryFleetContainingMember(shipId, out _)
		&& PilotRecruitment.RecruitableOperatorClassIds.Contains(profile.ClassId);

	public IReadOnlyList<IRecord> Apply(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (!CanApply(world, actorId, pilotId, shipId, hire.Profile))
			throw new InvalidOperationException("Pilot recruitment cannot be applied to the current world.");

		var inventory = world.ItemInventory!;
		var roster = world.PilotRegistry!;
		var identity = world.PilotIdentity!;
		var chassis = ShipCatalog.BaselineChassisFor(hire.Profile.ClassId);
		var declaration = new ShipSpawnDeclaration(shipId, chassis, EShipGearTier.T0);
		var pilot = Pilot.FromRecruitProfile(shipId, hire.Profile, pilotId);
		_previousFleet = world.FleetRegistry.FleetOf(actorId);
		_previousIdentity = identity.CaptureSnapshot();
		_previousCapabilities = runtime.StrategicCapabilities;

		inventory.Register(declaration, actorId);
		roster.Register(pilot);
		identity.Claim(pilot.Name, pilot.Nickname);
		world.FleetRegistry.Replace(new Fleet(
			_previousFleet.State,
			_previousFleet.Members.Concat([new FleetMember(shipId)]).ToArray(),
			_previousFleet.Registrations.Concat([declaration]).ToArray()));
		runtime.ReplaceStrategicCapabilities(roster.QueryCapabilitiesForAssigned(StarMapPilotCapabilities.Supports));
		return [new Record<PilotHireCommitted>(hire)];
	}

	public void Undo(StarMap world, ActorRuntime runtime, string actorId)
	{
		if (_previousFleet is null || _previousIdentity is null || _previousCapabilities is null)
			throw new InvalidOperationException("Pilot recruitment cannot be undone before it is applied.");

		world.PilotRegistry!.Remove(pilotId);
		world.ItemInventory!.Remove(shipId);
		world.PilotIdentity!.RestoreSnapshot(_previousIdentity);
		world.FleetRegistry.Replace(_previousFleet);
		runtime.ReplaceStrategicCapabilities(_previousCapabilities);
	}
}
