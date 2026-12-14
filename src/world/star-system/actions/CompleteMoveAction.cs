using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record CompleteMoveAction(
	string ActorId,
	string UnitId,
	long JourneyId) : IAction<StarMap, ActorRuntime>
{
	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		CompleteMoveDef.Instance;
}

public sealed class CompleteMoveDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	private const int PatrolDockStopTicks = 5;

	public static CompleteMoveDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];

	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime) =>
		action is CompleteMoveAction complete
		&& world.FleetRegistry.TryGet(complete.UnitId, out var unit)
		&& unit.State.Travel is FleetTravel.Journey journey
		&& journey.Id == complete.JourneyId;

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(
		IAction action,
		StarMap world,
		ActorRuntime runtime)
	{
		var complete = (CompleteMoveAction)action;
		if (!world.FleetRegistry.TryGet(complete.UnitId, out var unit)
			|| unit.State.Travel is not FleetTravel.Journey journey
			|| journey.Id != complete.JourneyId)
		{
			return [];
		}

		var destination = journey.Destination;
		var effects = new List<IEffect<StarMap, ActorRuntime>>();
		effects.AddRange(TravelFuelEffects.SettleBeforeStop(world, runtime, complete.UnitId));
		effects.Add(ClearJourneyRuntimeEffect.Instance);
		effects.Add(UpdateLocationEffect.StopAt(complete.UnitId, destination));

		if (world.DocksByPosition.TryGetValue(destination, out var dock))
		{
			if (unit.State.RoutePatrol is { } patrol
				&& world.DocksByPosition.TryGetValue(journey.Origin, out var previousDock))
			{
				var completedLegs = patrol.CompletedLegs + 1;
				var legsUntilDock = patrol.LegsUntilDock - 1;
				if (legsUntilDock == 0)
				{
					effects.Add(new SetActionCooldownEffect(PatrolDockStopTicks));
					legsUntilDock = 3 + (int)(StableSeedMixer.From(world.Seed)
						.Add("route-patrol-dock").Add(complete.UnitId).Add(completedLegs).Value % 3);
				}

				effects.Add(new UpdateRoutePatrolEffect(
					complete.UnitId, new RoutePatrolProgress(previousDock.Id, completedLegs, legsUntilDock)));
			}
			else if (unit.State.ChoreDockIds.Count > 0
				&& (!unit.State.CanShelterFromPirates || unit.State.NextChoreDockId() == dock.Id))
				effects.Add(new ReserveWorkOnArrivalEffect(complete.UnitId, dock.Id));

			return effects;
		}

		return effects;
	}
}
