using GrimSpace.Math.Grid;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Specs;

namespace GrimSpace.Units.Loadouts.Abilities;

public abstract record AbilitySpec
{
	public abstract EAbilityKind Kind { get; }
	public decimal HeatGenerated { get; init; } = HeatSpec.DefaultAbilityHeat;
	public int HeatCost { get; init; }
	public virtual bool RefundsHeatOnKill => false;

	public virtual int DamageUpgradeTier { get; init; }
	public virtual int RangeUpgradeTier { get; init; }
	public virtual int MaxDamageUpgrades => 0;
	public virtual int MaxRangeUpgrades => 0;

	public static AbilitySpec BaselineFor(EAbilityKind kind) =>
		kind switch
		{
			EAbilityKind.ScrapDroneSwarm => ScrapDroneSwarmSpec.Baseline,
			EAbilityKind.LightningCannon => LightningCannonSpec.Baseline,
			EAbilityKind.MinerBay => MinerBaySpec.Baseline,
			EAbilityKind.VoidBombLauncher => VoidBombLauncherSpec.Baseline,
			EAbilityKind.GoopGun => GoopGunSpec.Baseline,
			EAbilityKind.Ram => RamSpec.Baseline,
			EAbilityKind.HighVelocityRod => HighVelocityRodSpec.Baseline,
			EAbilityKind.RoadsWeDontNeedRoads => RoadsWeDontNeedRoadsSpec.Baseline,
			EAbilityKind.ProtectionDrone => ProtectionDroneSpec.Baseline,
			EAbilityKind.Sting => StingSpec.Baseline,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
		};

	public static AbilitySpec Create(
		EAbilityKind kind,
		int damageUpgradeTier = 0,
		int rangeUpgradeTier = 0)
	{
		var baseline = BaselineFor(kind);
		if (damageUpgradeTier < 0 || damageUpgradeTier > baseline.MaxDamageUpgrades)
			throw new ArgumentOutOfRangeException(
				nameof(damageUpgradeTier),
				$"{kind} damage upgrade tier must be between 0 and {baseline.MaxDamageUpgrades}.");
		if (rangeUpgradeTier < 0 || rangeUpgradeTier > baseline.MaxRangeUpgrades)
			throw new ArgumentOutOfRangeException(
				nameof(rangeUpgradeTier),
				$"{kind} range upgrade tier must be between 0 and {baseline.MaxRangeUpgrades}.");

		return baseline.ApplyUpgrades(damageUpgradeTier, rangeUpgradeTier);
	}

	protected virtual AbilitySpec ApplyUpgrades(int damageUpgradeTier, int rangeUpgradeTier) => this;

	public MountRuntimeCounters CreateInitialRuntime() =>
		this switch
		{
			IPerTurnAbility perTurn => new MountRuntimeCounters
			{
				UsesRemaining = perTurn.UsesPerTurn,
				PendingHeatRefund = 0,
			},
			_ => new MountRuntimeCounters
			{
				UsesRemaining = 0,
				PendingHeatRefund = 0,
			},
		};

	public void AdvanceRound(MountRuntimeCounters runtime)
	{
		if (this is IPerTurnAbility perTurn)
			runtime.UsesRemaining = perTurn.UsesPerTurn;
	}
}

public sealed record ScrapDroneSwarmSpec(
	int UsesPerTurn,
	int Damage,
	int Heal,
	int BurstRange) : AbilitySpec, IAreaDamage, IPerTurnAbility
{
	public const int MaxDamageUpgradeTier = 3;
	public const int MaxRangeUpgradeTier = 3;
	public static ScrapDroneSwarmSpec Baseline { get; } = new(
		UsesPerTurn: 1,
		Damage: 100,
		Heal: 100,
		BurstRange: 2);

	public override EAbilityKind Kind => EAbilityKind.ScrapDroneSwarm;
	public override int MaxDamageUpgrades => MaxDamageUpgradeTier;
	public override int MaxRangeUpgrades => MaxRangeUpgradeTier;
	int IPerTurnAbility.UsesPerTurn => UsesPerTurn;
	int IAreaDamage.Damage => Damage;

	protected override AbilitySpec ApplyUpgrades(int damageUpgradeTier, int rangeUpgradeTier) =>
		this with
		{
			Damage = Baseline.Damage + damageUpgradeTier * 100,
			BurstRange = BurstRange + rangeUpgradeTier,
			DamageUpgradeTier = damageUpgradeTier,
			RangeUpgradeTier = rangeUpgradeTier,
		};

	public IReadOnlyList<Coord> GetArea(Coord origin, Coord direction, Coord fore, Coord dorsal)
	{
		var starboard = Coord.Cross(dorsal, fore);
		var (apexPort, outwardStep) = Coord.Dot(direction, starboard) > 0 ? (-1, -1) : (1, 1);
		var cells = new List<Coord>();
		for (var outward = 0; outward <= BurstRange; outward++)
		{
			var port = apexPort + outwardStep * outward;
			for (var foreOffset = -outward; foreOffset <= outward; foreOffset++)
			{
				for (var dorsalOffset = -outward; dorsalOffset <= outward; dorsalOffset++)
				{
					if (System.Math.Abs(foreOffset) + System.Math.Abs(dorsalOffset) > outward)
						continue;

					cells.Add(origin + fore * foreOffset + starboard * (-port) + dorsal * dorsalOffset);
				}
			}
		}

		return cells;
	}
}

public sealed record LightningCannonSpec(
	int UsesPerTurn,
	int Damage,
	int LineLength,
	int MaxChains,
	int ChainRange = 3,
	int ChainFalloffPercentPerHop = 25) : AbilitySpec, IAreaDamage, IPerTurnAbility
{
	public const int MaxDamageUpgradeTier = 3;
	public const int MaxRangeUpgradeTier = 3;
	public static LightningCannonSpec Baseline { get; } = new(
		UsesPerTurn: 1,
		Damage: 200,
		LineLength: 7,
		MaxChains: 1);

	public override EAbilityKind Kind => EAbilityKind.LightningCannon;
	public override int MaxDamageUpgrades => MaxDamageUpgradeTier;
	public override int MaxRangeUpgrades => MaxRangeUpgradeTier;
	int IPerTurnAbility.UsesPerTurn => UsesPerTurn;
	int IAreaDamage.Damage => Damage;

	protected override AbilitySpec ApplyUpgrades(int damageUpgradeTier, int rangeUpgradeTier) =>
		this with
		{
			Damage = Baseline.Damage + damageUpgradeTier * 100,
			LineLength = Baseline.LineLength + rangeUpgradeTier,
			DamageUpgradeTier = damageUpgradeTier,
			RangeUpgradeTier = rangeUpgradeTier,
		};

	public IReadOnlyList<Coord> GetArea(Coord origin, Coord direction, Coord fore, Coord dorsal)
	{
		var cells = new List<Coord>(LineLength);
		for (var along = 1; along <= LineLength; along++)
			cells.Add(origin + direction * along);

		return cells;
	}
}

public sealed record MinerBaySpec(
	ShipSpec ChildSpec,
	int MaxLivingChildren) : AbilitySpec, ISpawnable
{
	public static MinerBaySpec Baseline { get; } = new(
		RepurposedMinerSpec.Instance,
		MaxLivingChildren: 5)
	{
		HeatGenerated = 0,
		HeatCost = 60,
	};

	public override EAbilityKind Kind => EAbilityKind.MinerBay;
	ShipSpec ISpawnable.ChildSpec => ChildSpec;
	int ISpawnable.MaxLivingChildren => MaxLivingChildren;
}

public sealed record VoidBombLauncherSpec(
	int FuelTurns,
	int MovementActionPoints,
	int ForwardMoveApCost,
	int LateralMoveApCost,
	int BlastRadius,
	int BlastDamage) : AbilitySpec, ISpawnable
{
	public static VoidBombLauncherSpec Baseline { get; } = new(
		FuelTurns: VoidBombSpec.FuelTurns,
		MovementActionPoints: VoidBombSpec.MovementActionPoints,
		ForwardMoveApCost: VoidBombSpec.ForwardMoveApCost,
		LateralMoveApCost: VoidBombSpec.LateralMoveApCost,
		BlastRadius: VoidBombSpec.BlastRadius,
		BlastDamage: VoidBombSpec.BlastDamage)
	{
		HeatGenerated = 0,
		HeatCost = 60,
	};

	public override EAbilityKind Kind => EAbilityKind.VoidBombLauncher;
	public override int MaxDamageUpgrades => 1;
	public override int MaxRangeUpgrades => 1;
	ShipSpec ISpawnable.ChildSpec => VoidBombSpec.Instance;
	int ISpawnable.MaxLivingChildren => 0;

	protected override AbilitySpec ApplyUpgrades(int damageUpgradeTier, int rangeUpgradeTier) =>
		this with
		{
			FuelTurns = FuelTurns + rangeUpgradeTier,
			BlastRadius = BlastRadius + rangeUpgradeTier,
			BlastDamage = Baseline.BlastDamage + damageUpgradeTier * 200,
			DamageUpgradeTier = damageUpgradeTier,
			RangeUpgradeTier = rangeUpgradeTier,
		};

	public int? MoveApCost(ESpatialOrientation direction) =>
		direction switch
		{
			ESpatialOrientation.Forward => ForwardMoveApCost,
			ESpatialOrientation.Port
				or ESpatialOrientation.Starboard
				or ESpatialOrientation.Dorsal
				or ESpatialOrientation.Ventral => LateralMoveApCost,
			_ => null,
		};
}

public sealed record GoopGunSpec(
	int Range = 3,
	int HalfWidth = 1,
	int HalfHeight = 1,
	int RecoilCells = 3,
	int DurationTicks = 2) : AbilitySpec, IAreaDamage
{
	public static GoopGunSpec Baseline { get; } = new()
	{
		HeatGenerated = 0,
		HeatCost = 40,
	};

	int IAreaDamage.Damage => 0;

	public override EAbilityKind Kind => EAbilityKind.GoopGun;

	public IReadOnlyList<Coord> GetArea(Coord origin, Coord direction, Coord fore, Coord dorsal)
	{
		var starboard = Coord.Cross(dorsal, fore);
		var center = origin + direction * Range;
		var cells = new List<Coord>();
		for (var port = -HalfWidth; port <= HalfWidth; port++)
		{
			for (var dorsalOffset = -HalfHeight; dorsalOffset <= HalfHeight; dorsalOffset++)
				cells.Add(center + starboard * (-port) + dorsal * dorsalOffset);
		}

		return cells;
	}
}

public sealed record RamSpec(
	int UsesPerTurn,
	int Damage,
	int Range) : AbilitySpec, IPerTurnAbility, IAreaDamage
{
	public const int MaxDamageUpgradeTier = 3;
	public const int MaxRangeUpgradeTier = 3;
	public static RamSpec Baseline { get; } = new(
		UsesPerTurn: 1,
		Damage: 300,
		Range: 3);

	public override EAbilityKind Kind => EAbilityKind.Ram;
	public override int MaxDamageUpgrades => MaxDamageUpgradeTier;
	public override int MaxRangeUpgrades => MaxRangeUpgradeTier;
	int IPerTurnAbility.UsesPerTurn => UsesPerTurn;
	int IAreaDamage.Damage => Damage;

	protected override AbilitySpec ApplyUpgrades(int damageUpgradeTier, int rangeUpgradeTier) =>
		this with
		{
			Damage = Baseline.Damage + damageUpgradeTier * 100,
			Range = Baseline.Range + rangeUpgradeTier,
			DamageUpgradeTier = damageUpgradeTier,
			RangeUpgradeTier = rangeUpgradeTier,
		};

	public IReadOnlyList<Coord> GetArea(Coord origin, Coord direction, Coord fore, Coord dorsal)
	{
		var cells = new List<Coord>(Range);
		for (var along = 1; along <= Range; along++)
			cells.Add(origin + direction * along);
		return cells;
	}
}

public sealed record HighVelocityRodSpec(
	int UsesPerTurn = 1,
	int Damage = 70,
	int Range = 4,
	int HullBreachDamagePercent = 350) : AbilitySpec, IPerTurnAbility, IAreaDamage
{
	public static HighVelocityRodSpec Baseline { get; } = new();
	public override EAbilityKind Kind => EAbilityKind.HighVelocityRod;

	public IReadOnlyList<Coord> GetArea(Coord origin, Coord direction, Coord fore, Coord dorsal) =>
		Enumerable.Range(1, Range).Select(distance => origin + direction * distance).ToArray();
}

public sealed record StingSpec(
	int UsesPerTurn = 1,
	int Damage = 40,
	int Range = 3,
	int ShieldDamageBonusPercent = 50) : AbilitySpec, IPerTurnAbility, IAreaDamage
{
	public static StingSpec Baseline { get; } = new();
	public override EAbilityKind Kind => EAbilityKind.Sting;

	public IReadOnlyList<Coord> GetArea(Coord origin, Coord direction, Coord fore, Coord dorsal) =>
		Enumerable.Range(1, Range).Select(distance => origin + direction * distance).ToArray();
}

public sealed record RoadsWeDontNeedRoadsSpec(
	int Range = 4) : AbilitySpec
{
	public static RoadsWeDontNeedRoadsSpec Baseline { get; } = new()
	{
		HeatGenerated = 0,
		HeatCost = 70,
	};

	public override EAbilityKind Kind => EAbilityKind.RoadsWeDontNeedRoads;
	public override bool RefundsHeatOnKill => true;
}

public sealed record ProtectionDroneSpec(
	int BuffDurationEndPasses = 2,
	int DamageTakenPercent = 90) : AbilitySpec
{
	public static ProtectionDroneSpec Baseline { get; } = new()
	{
		HeatGenerated = 0,
		HeatCost = 40,
	};

	public override EAbilityKind Kind => EAbilityKind.ProtectionDrone;
}

public interface IPerTurnAbility
{
	int UsesPerTurn { get; }
}
