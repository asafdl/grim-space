using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;
using GrimSpace.Units.Maneuvering;

namespace GrimSpace.Battle.Player;

public sealed record UnitDisplayState(
	string Id,
	EType Type,
	int Initiative,
	ShipLoadout Loadout,
	Coord Position,
	Coord Fore,
	Coord Dorsal,
	int CurrentHullPoints,
	int BaseHullPoints,
	FaceShieldPoints CurrentShieldPoints,
	int CurrentActionPoints,
	int CurrentManeuverPoints,
	ManeuverabilitySpec Maneuverability,
	HeatSpec HeatProfile,
	int Heat,
	bool Overdrive,
	bool Overheat,
	IReadOnlyList<MountDisplayState> Mounts,
	int FuelRemaining,
	VoidBombProjectile? Projectile,
	bool IsAlive,
	IReadOnlyList<PilotCapabilityGrant> PilotCapabilities,
	string? PilotPortraitId,
	bool ShieldsUpUsedThisTurn,
	int OverchargeEnginesCooldownRemaining,
	bool ShieldBraceUsedThisTurn = false,
	bool HeatVentsUsedThisTurn = false,
	IReadOnlyList<BattleStatus>? Statuses = null,
	int MarkWeakspotCooldownRemaining = 0,
	int ShieldRegenerationPerTurn = 0)
{
	public static UnitDisplayState Capture(State state, ActorRuntime runtime) =>
		new(
			state.Id,
			state.Type,
			state.Initiative,
			state.Loadout.DeepCopy(),
			state.Position,
			state.Fore,
			state.Dorsal,
			state.CurrentHullPoints,
			state.Loadout.BaseHullPoints,
			state.CurrentShieldPoints.Clone(),
			state.CurrentActionPoints,
			state.CurrentManeuverPoints,
			state.Maneuverability,
			state.HeatProfile,
			state.Heat,
			state.Overdrive,
			state.Overheat,
			state.Loadout.InstalledAbilities
				.Select(installed => MountDisplayState.Capture(
					installed,
					state.MountRuntimeFor(installed.Mount)))
				.ToList(),
			state.FuelRemaining,
			state.Projectile,
			state.IsAlive,
			runtime.PilotCapabilityGrants.ToArray(),
			runtime.PortraitId,
			state.ShieldsUpUsedThisTurn,
			state.OverchargeEnginesCooldownRemaining,
			state.ShieldBraceUsedThisTurn,
			state.HeatVentsUsedThisTurn,
			state.Statuses.Select(status => status.DeepCopy()).ToArray(),
			state.MarkWeakspotCooldownRemaining,
			state.ShieldRegenerationPerTurn);

	public bool ShieldBraceActive => Statuses?.OfType<ShieldBraceStatus>().Any() == true;

	public int BaseActionPoints => Maneuverability.BaseActionPoints;
	public int BaseManeuverPoints => Maneuverability.BaseManeuverPoints;
	public int HeatCapacity => HeatProfile.EffectiveCapacity;

	public int UsesRemaining(EAbilityKind kind) =>
		Mounts
			.Where(mount => mount.Mount.Kind == kind)
			.Sum(mount => mount.UsesRemaining);

	public int MaxUsesPerTurn(EAbilityKind kind) =>
		Mounts
			.Where(mount => mount.Mount.Kind == kind)
			.Sum(mount => mount.UsesPerTurn);

	public int ReadyMounts(EAbilityKind kind) =>
		Mounts.Count(mount =>
			mount.Mount.Kind == kind
			&& CanUseMountedAbility(mount));

	public int MountCount(EAbilityKind kind) =>
		Mounts.Count(mount => mount.Mount.Kind == kind);

	public bool CanUseMountedAbility(MountDisplayState mount)
	{
		var installed = Loadout.InstalledAbilities.FirstOrDefault(ability => ability.Mount == mount.Mount);
		if (installed is null)
			return false;
		if (installed.Spec is IPerTurnAbility)
			return mount.UsesRemaining > 0;
		return !Overdrive
			&& installed.Spec.HeatCost > 0
			&& Heat >= installed.Spec.HeatCost;
	}

	public int PerTurnUsesCooldownRemaining(EAbilityKind kind) =>
		MaxUsesPerTurn(kind) > 0 && UsesRemaining(kind) == 0 ? 1 : 0;

	public BodyFrame ToBodyFrame() =>
		new(Position, Fore, Dorsal, Coord.Cross(Dorsal, Fore));

	public State ToState()
	{
		var shields = CurrentShieldPoints.Clone();
		var state = new State
		{
			Id = Id,
			Type = Type,
			Initiative = Initiative,
			Loadout = Loadout.DeepCopy(),
			Position = Position,
			Fore = Fore,
			Dorsal = Dorsal,
			Starboard = Coord.Cross(Dorsal, Fore),
			CurrentActionPoints = CurrentActionPoints,
			CurrentManeuverPoints = CurrentManeuverPoints,
			CurrentHullPoints = CurrentHullPoints,
			CurrentShieldPoints = shields,
			ShieldRegenerationPerTurn = ShieldRegenerationPerTurn,
			FuelRemaining = FuelRemaining,
			Projectile = Projectile,
			Maneuverability = Maneuverability,
			HeatProfile = HeatProfile,
			Heat = Heat,
			Overdrive = Overdrive,
			Overheat = Overheat,
			ShieldsUpUsedThisTurn = ShieldsUpUsedThisTurn,
			OverchargeEnginesCooldownRemaining = OverchargeEnginesCooldownRemaining,
			ShieldBraceUsedThisTurn = ShieldBraceUsedThisTurn,
			HeatVentsUsedThisTurn = HeatVentsUsedThisTurn,
			MarkWeakspotCooldownRemaining = MarkWeakspotCooldownRemaining,
		};
		foreach (var mount in Mounts)
		{
			state.MountRuntime[mount.Mount] = new MountRuntimeCounters
			{
				UsesRemaining = mount.UsesRemaining,
				PendingHeatRefund = mount.PendingHeatRefund,
			};
		}

		if (Statuses is not null)
			state.Statuses.AddRange(Statuses.Select(status => status.DeepCopy()));

		return state;
	}
}
