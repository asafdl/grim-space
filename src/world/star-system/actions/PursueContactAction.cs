using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Contact;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Runtime;
using GrimSpace.World.StarSystem.Units;

namespace GrimSpace.World.StarSystem.Actions;

public sealed record PursueContactAction(
	string ActorId,
	ContactTarget Target,
	Coord Destination,
	TransitPath Path,
	EContactIntent Intent) : IAction<StarMap, ActorRuntime>
{
	public IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>> Definition =>
		PursueContactDef.Instance;
}

public sealed class PursueContactDef
	: IActionDef<IAction, StarMap, ActorRuntime, IEffect<StarMap, ActorRuntime>>
{
	public static PursueContactDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(StarMap world, ActorRuntime runtime, string actorId) => [];

	public bool IsPossible(IAction action, StarMap world, ActorRuntime runtime) => true;

	public bool IsLegal(IAction action, StarMap world, ActorRuntime runtime) =>
		action is PursueContactAction pursue
		&& world.FleetRegistry.TryGet(pursue.ActorId, out var initiator)
		&& !WorkScheduler.HasAssignment(world, pursue.ActorId)
		&& pursue.Target switch
		{
			FleetContactTarget fleet =>
				pursue.Intent is EContactIntent.Engagement
					or EContactIntent.DeliveryMeeting
					or EContactIntent.BlackMarketMeeting
				&& pursue.ActorId != fleet.UnitId
				&& world.FleetRegistry.TryGet(fleet.UnitId, out var target)
				&& (pursue.Intent != EContactIntent.Engagement
					|| initiator.State.Type != EType.PlayerFleet
					|| FactionRelations.IsHostile(initiator.State.Faction, target.State.Faction)),
			WreckContactTarget wreck =>
				pursue.Intent == EContactIntent.WreckInvestigation
				&& WreckageQueries.IsActiveWreckContractForHolder(
					world,
					pursue.ActorId,
					wreck.ContractId),
			_ => false,
		};

	public IReadOnlyList<IEffect<StarMap, ActorRuntime>> Resolve(
		IAction action,
		StarMap world,
		ActorRuntime runtime)
	{
		var pursue = (PursueContactAction)action;
		return ResolveEffects(pursue, world, runtime);
	}

	internal static IReadOnlyList<IEffect<StarMap, ActorRuntime>> ResolveEffects(
		PursueContactAction pursue,
		StarMap world,
		ActorRuntime runtime)
	{
		var unit = world.FleetRegistry.FleetOf(pursue.ActorId);
		var origin = unit.State.PositionAt(world, runtime.CachedPath, 0).Position;

		var effects = new List<IEffect<StarMap, ActorRuntime>>
		{
			CancelPendingMoveEffect.Instance,
		};

		switch (pursue.Target)
		{
			case FleetContactTarget fleet:
				if (pursue.Intent == EContactIntent.Engagement)
				{
					if (!string.Equals(
						unit.State.CurrentEngagement?.Hunting,
						fleet.UnitId,
						StringComparison.Ordinal))
					{
						effects.Add(new ClearPursueContactEffect(pursue.ActorId));
						effects.Add(new SetEngagementIntentEffect(pursue.ActorId, fleet.UnitId));
					}
				}
				else
					effects.Add(new ClearPursueContactEffect(pursue.ActorId));
				effects.Add(new SetTravelTargetEffect(
					pursue.ActorId,
					TravelTarget.Fleet(fleet.UnitId, pursue.Intent)));
				break;
			case WreckContactTarget wreck:
				effects.Add(new ClearPursueContactEffect(pursue.ActorId));
				effects.Add(new SetTravelTargetEffect(pursue.ActorId, TravelTarget.Wreck(wreck.ContractId)));
				break;
		}

		effects.AddRange(MovementEffects.BeginJourney(
			pursue.ActorId,
			runtime,
			world,
			origin,
			pursue.Destination,
			pursue.Path.WithSpeedMultiplier(
				EngagementQueries.PursuitSpeedMultiplier(unit.State, pursue.Intent))));

		if (pursue.Intent == EContactIntent.Engagement
			&& pursue.Target is FleetContactTarget fleetTarget
			&& world.FleetRegistry.TryGet(fleetTarget.UnitId, out var pursuitTarget))
		{
			PursuitPlanner.RecordReplan(
				runtime,
				world.Timeline.Clock.Current,
				pursuitTarget.State,
				pursue.Destination);
		}

		return effects;
	}
}
