using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;
using GrimSpace.Battle.Ids;
using GrimSpace.Battle.Statuses;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Maneuvering;

namespace GrimSpace.Battle.Units;

public sealed class State
{
	private int _shieldRegenerationPerTurn;

	public required string Id { get; init; }
	public required EType Type { get; init; }
	public required int Initiative { get; set; }
	public required ShipLoadout Loadout { get; set; }
	/// <summary>Pre-modifier base hull for outcome handoff when battle max hull was scaled.</summary>
	public int? HullHandoffBasePoints { get; set; }
	/// <summary>Pre-modifier base shields for outcome handoff when battle max shields were reduced.</summary>
	public FaceShieldPoints? ShieldHandoffBasePoints { get; set; }
	public Coord Position { get; set; }
	public Coord Fore { get; set; }
	public Coord Dorsal { get; set; }
	public Coord Starboard { get; set; }
	public int CurrentActionPoints { get; set; }
	public int CurrentManeuverPoints { get; set; }
	public int CurrentHullPoints { get; set; }
	public FaceShieldPoints CurrentShieldPoints { get; set; } = new();
	public int ShieldRegenerationPerTurn
	{
		get => _shieldRegenerationPerTurn;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_shieldRegenerationPerTurn = value;
		}
	}
	public Dictionary<AbilityMount, MountRuntimeCounters> MountRuntime { get; } = new();
	public int FuelRemaining { get; set; }
	public VoidBombProjectile? Projectile { get; set; }
	public string ParentId { get; set; } = BattleActorIds.Rules;
	public List<BattleStatus> Statuses { get; } = [];

	public bool Has<T>() where T : BattleStatus => StatusOf<T>() is not null;

	public T? StatusOf<T>() where T : BattleStatus
	{
		foreach (var status in Statuses)
		{
			if (status is T typed)
				return typed;
		}

		return null;
	}

	public void RemoveStatus<T>() where T : BattleStatus => Statuses.RemoveAll(status => status is T);
	public bool ShieldsUpUsedThisTurn { get; set; }
	public bool HeatVentsUsedThisTurn { get; set; }
	public bool ShieldBraceUsedThisTurn { get; set; }
	public HashSet<string> CryoPlumesCooledThisTurn { get; } = new(StringComparer.Ordinal);
	public int OverchargeEnginesCooldownRemaining { get; set; }
	public int MarkWeakspotCooldownRemaining { get; set; }
	public int DefensiveManeuversMpUsed { get; set; }
	public int ShieldDynamoGrantedPerFace { get; set; }
	public required ManeuverabilitySpec Maneuverability { get; set; }
	public required HeatSpec HeatProfile { get; set; }
	public int Heat { get; set; }
	public bool Overdrive { get; set; }
	public bool Overheat { get; set; }

	public bool IsAlive => CurrentHullPoints > 0;

	public VoidBombProjectile RequireProjectile() =>
		Projectile
		?? throw new InvalidOperationException($"Actor '{Id}' has no torpedo projectile profile.");

	public InstalledAbility? FindInstalled(EAbilityKind kind, ESpatialOrientation mountedOn)
	{
		foreach (var installed in Loadout.InstalledAbilities)
		{
			if (installed.Mount == new AbilityMount(kind, mountedOn))
				return installed;
		}

		return null;
	}

	public InstalledAbility? FindInstalled(EAbilityKind kind) =>
		Loadout.InstalledAbilities.FirstOrDefault(installed => installed.Spec.Kind == kind);

	public MountRuntimeCounters MountRuntimeFor(AbilityMount mount) => MountRuntime[mount];

	public int UsesRemaining(AbilityMount mount) =>
		MountRuntime.TryGetValue(mount, out var runtime) ? runtime.UsesRemaining : 0;

	public int UsesRemaining(EAbilityKind kind) =>
		Loadout.InstalledAbilities
			.Where(installed => installed.Spec.Kind == kind)
			.Sum(installed => UsesRemaining(installed.Mount));

	public int MaxUsesPerTurn(EAbilityKind kind) =>
		Loadout.InstalledAbilities
			.Where(installed => installed.Spec.Kind == kind)
			.Sum(installed => installed.Spec is IPerTurnAbility perTurn ? perTurn.UsesPerTurn : 0);

	public int PendingHeatRefund(AbilityMount mount) =>
		MountRuntime.TryGetValue(mount, out var runtime) ? runtime.PendingHeatRefund : 0;

	public bool CanUseMountedAbility(AbilityMount mount)
	{
		var installed = FindInstalled(mount.Kind, mount.Facet);
		if (installed is null)
			return false;
		if (installed.Spec is IPerTurnAbility)
			return UsesRemaining(mount) > 0;
		return !Overdrive
			&& installed.Spec.HeatCost > 0
			&& Heat >= installed.Spec.HeatCost;
	}

	public int ReadyMounts(EAbilityKind kind) =>
		Loadout.InstalledAbilities.Count(installed =>
			installed.Spec.Kind == kind
			&& CanUseMountedAbility(installed.Mount));

	public int MountCount(EAbilityKind kind) =>
		Loadout.InstalledAbilities.Count(installed => installed.Spec.Kind == kind);

	/// <summary>Maps battle hull back to persistent ship hull, preserving missing points against the pre-mod base.</summary>
	public int HullPointsForHandoff()
	{
		if (HullHandoffBasePoints is not { } handoffBase)
			return CurrentHullPoints;

		var missing = System.Math.Max(0, Loadout.BaseHullPoints - CurrentHullPoints);
		return System.Math.Max(0, handoffBase - missing);
	}

	/// <summary>Maps battle shields back to persistent ship shields, preserving missing points against the pre-mod base.</summary>
	public FaceShieldPoints ShieldPointsForHandoff()
	{
		if (ShieldHandoffBasePoints is null)
			return CurrentShieldPoints.Clone();

		var handoff = new FaceShieldPoints();
		foreach (ESpatialOrientation face in Enum.GetValues<ESpatialOrientation>())
		{
			var missing = System.Math.Max(0, Loadout.BaseShieldPoints[face] - CurrentShieldPoints[face]);
			handoff[face] = System.Math.Max(0, ShieldHandoffBasePoints[face] - missing);
		}
		return handoff;
	}

	public State Clone()
	{
		var copy = new State
		{
			Id = Id,
			Type = Type,
			Initiative = Initiative,
			Loadout = Loadout.DeepCopy(),
			Position = Position,
			Fore = Fore,
			Dorsal = Dorsal,
			Starboard = Starboard,
			CurrentActionPoints = CurrentActionPoints,
			CurrentManeuverPoints = CurrentManeuverPoints,
			CurrentHullPoints = CurrentHullPoints,
			HullHandoffBasePoints = HullHandoffBasePoints,
			ShieldHandoffBasePoints = ShieldHandoffBasePoints?.Clone(),
			CurrentShieldPoints = CurrentShieldPoints.Clone(),
			ShieldRegenerationPerTurn = ShieldRegenerationPerTurn,
			FuelRemaining = FuelRemaining,
			Projectile = Projectile,
			ParentId = ParentId,
			ShieldsUpUsedThisTurn = ShieldsUpUsedThisTurn,
			HeatVentsUsedThisTurn = HeatVentsUsedThisTurn,
			ShieldBraceUsedThisTurn = ShieldBraceUsedThisTurn,
			OverchargeEnginesCooldownRemaining = OverchargeEnginesCooldownRemaining,
			MarkWeakspotCooldownRemaining = MarkWeakspotCooldownRemaining,
			DefensiveManeuversMpUsed = DefensiveManeuversMpUsed,
			ShieldDynamoGrantedPerFace = ShieldDynamoGrantedPerFace,
			Maneuverability = Maneuverability,
			HeatProfile = HeatProfile,
			Heat = Heat,
			Overdrive = Overdrive,
			Overheat = Overheat,
		};
		foreach (var (mount, runtime) in MountRuntime)
			copy.MountRuntime[mount] = runtime.Clone();
		copy.CryoPlumesCooledThisTurn.UnionWith(CryoPlumesCooledThisTurn);
		copy.Statuses.AddRange(Statuses.Select(status => status.DeepCopy()));
		return copy;
	}

	public static State FromShipInstance(ShipInstance ship, Coord position) =>
		FromShipInstance(ship, position, Coord.Forward, Coord.Up);

	public static State FromShipInstance(
		ShipInstance ship,
		Coord position,
		Coord fore,
		Coord dorsal,
		string parentId = BattleActorIds.Rules)
	{
		var projectile = ship.Spec.Chassis == EType.VoidBomb
			? VoidBombProjectile.CatalogDefault()
			: null;
		var combat = ship.CreateCombatConfiguration();
		var state = new State
		{
			Id = ship.Id,
			Type = ship.Spec.Chassis,
			Initiative = combat.Initiative,
			Loadout = combat.Loadout.DeepCopy(),
			HullHandoffBasePoints = combat.HandoffBaseHullPoints,
			ShieldHandoffBasePoints = combat.HandoffBaseShieldPoints?.Clone(),
			Position = position,
			Fore = fore,
			Dorsal = dorsal,
			Starboard = Coord.Cross(dorsal, fore),
			CurrentActionPoints = combat.Maneuverability.BaseActionPoints,
			CurrentManeuverPoints = combat.Maneuverability.BaseManeuverPoints,
			CurrentHullPoints = combat.CurrentHullPoints,
			CurrentShieldPoints = combat.CurrentShieldPoints.Clone(),
			ShieldRegenerationPerTurn = combat.ShieldRegenerationPerTurn,
			FuelRemaining = 0,
			Projectile = projectile,
			ParentId = parentId,
			Maneuverability = combat.Maneuverability,
			HeatProfile = combat.Heat,
			Heat = 0,
		};
		foreach (var installed in combat.Loadout.InstalledAbilities)
			state.MountRuntime[installed.Mount] = installed.Spec.CreateInitialRuntime();
		return state;
	}
}
