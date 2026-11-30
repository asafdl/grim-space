using System.Collections.Frozen;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Battle.Actions;

public sealed record StingAction(string ActorId, ESpatialOrientation MountedOn)
	: IAction<BattleWorld, ActorRuntime>, IOrientedAction
{
	ESpatialOrientation IOrientedAction.Orientation => MountedOn;

	private static readonly string[] ActionTags = [BattleActionTags.Attack];
	IReadOnlyList<string> IAction.Tags => ActionTags;
	public IActionDef<IAction, BattleWorld, ActorRuntime, IEffect<BattleWorld, ActorRuntime>> Definition =>
		StingDef.Instance;
}

public sealed class StingDef
	: IActionDef<IAction, BattleWorld, ActorRuntime, IEffect<BattleWorld, ActorRuntime>>,
		IOrientedActionDef, IAreaActionDef
{
	public static StingDef Instance { get; } = new();
	public bool IsBlockable => true;

	public StingAction Bind(string actorId, ESpatialOrientation mountedOn) =>
		new(actorId, mountedOn);

	IAction IOrientedActionDef.Bind(string actorId, ESpatialOrientation orientation) =>
		Bind(actorId, orientation);

	public IEnumerable<IAction> Discover(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		foreach (var installed in world.StateOf(actorId).Loadout.InstalledAbilities)
		{
			if (installed.Kind != EAbilityKind.Sting)
				continue;
			var action = Bind(actorId, installed.MountedOn);
			if (IsLegal(action, world, runtime))
				yield return action;
		}
	}

	public bool IsPossible(IAction action, BattleWorld world, ActorRuntime runtime)
	{
		var sting = Cast(action);
		return world.StateOf(sting.ActorId).FindInstalled(EAbilityKind.Sting, sting.MountedOn) is not null;
	}

	public bool IsLegal(IAction action, BattleWorld world, ActorRuntime runtime)
	{
		var sting = Cast(action);
		var state = world.StateOf(sting.ActorId);
		var installed = state.FindInstalled(EAbilityKind.Sting, sting.MountedOn);
		return state.IsAlive
			&& !state.Overheat
			&& installed is not null
			&& state.UsesRemaining(installed.Mount) > 0;
	}

	public IReadOnlyList<IEffect<BattleWorld, ActorRuntime>> Resolve(
		IAction action, BattleWorld world, ActorRuntime runtime)
	{
		var sting = Cast(action);
		var state = world.StateOf(sting.ActorId);
		var installed = state.FindInstalled(EAbilityKind.Sting, sting.MountedOn)
			?? throw new InvalidOperationException("Sting is not installed on this mount.");
		if (installed.Spec is not StingSpec spec)
			throw new InvalidOperationException("Sting spec missing.");
		var cells = AffectedCells(sting, world);
		return
		[
			new HeatChangeEffect(spec.HeatCost),
			.. AttackEffects.Area(
				world, sting.ActorId, EImpactCause.Sting, cells, spec.Damage, state.Position,
				shieldDamageBonusPercent: spec.ShieldDamageBonusPercent),
			new MountUsesChangeEffect(installed.Mount, -1),
			.. AttackEffects.Erosion(world, cells, state.Position),
		];
	}

	public IReadOnlySet<Coord> AffectedCells(StingAction action, BattleWorld world)
	{
		var state = world.StateOf(action.ActorId);
		if (state.FindInstalled(EAbilityKind.Sting, action.MountedOn)?.Spec is not StingSpec spec)
			return FrozenSet<Coord>.Empty;
		var step = BodyFrame.From(state).Step(action.MountedOn);
		return AbilityArea.StraightUntilBlocked(world, state.Position, step, spec.Range);
	}

	IReadOnlySet<Coord> IAreaActionDef.AffectedCells(IAction action, BattleWorld world) =>
		AffectedCells(Cast(action), world);

	private static StingAction Cast(IAction action) =>
		action as StingAction ?? throw new ArgumentException($"Expected {nameof(StingAction)}.", nameof(action));
}
