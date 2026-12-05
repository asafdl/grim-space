using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests;

internal static class StateMountTestKit
{
	public static int UsesRemaining(State state, EAbilityKind kind) =>
		state.UsesRemaining(kind);

	public static int PendingHeatRefund(State state, EAbilityKind kind) =>
		state.Loadout.InstalledAbilities
			.Where(installed => installed.Spec.Kind == kind)
			.Select(installed => state.PendingHeatRefund(installed.Mount))
			.DefaultIfEmpty()
			.Max();

	public static int UsesRemaining(
		State state,
		EAbilityKind kind,
		ESpatialOrientation mountedOn) =>
		state.UsesRemaining(new AbilityMount(kind, mountedOn));

	public static int PendingHeatRefund(
		State state,
		EAbilityKind kind,
		ESpatialOrientation mountedOn) =>
		state.PendingHeatRefund(new AbilityMount(kind, mountedOn));

	public static void SetUsesRemaining(State state, EAbilityKind kind, int uses)
	{
		foreach (var mount in state.MountRuntime.Keys.Where(mount => mount.Kind == kind))
			state.MountRuntimeFor(mount).UsesRemaining = uses;
	}

	public static void SetPendingHeatRefund(State state, EAbilityKind kind, int amount)
	{
		foreach (var mount in state.MountRuntime.Keys.Where(mount => mount.Kind == kind))
			state.MountRuntimeFor(mount).PendingHeatRefund = amount;
	}

	public static void GrantHeat(State state, int heat) =>
		state.Heat = System.Math.Clamp(heat, 0, state.HeatProfile.EffectiveCapacity);

	public static void FundAbility(State state, EAbilityKind kind)
	{
		var cost = state.FindInstalled(kind)?.Spec.HeatCost
			?? throw new InvalidOperationException($"{kind} is not installed.");
		if (cost > 0)
			GrantHeat(state, cost);
	}
}
