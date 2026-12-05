using GrimSpace.Math.Grid;

namespace GrimSpace.Units.Loadouts.Abilities;

/// <summary>
/// One ability installed on one ship facet.
/// </summary>
public sealed record InstalledAbility
{
	private readonly IReadOnlyList<CoreModifier> _abilityModifiers;
	private readonly AbilitySpec _spec;

	public EAbilityKind Kind { get; }
	public ESpatialOrientation MountedOn { get; }
	public int DamageUpgradeTier { get; }
	public int RangeUpgradeTier { get; }
	public IReadOnlyList<CoreModifier> AbilityModifiers => _abilityModifiers;
	public AbilitySpec Spec => _spec;
	public AbilityMount Mount => new(Kind, MountedOn);

	public InstalledAbility(
		EAbilityKind kind,
		ESpatialOrientation mountedOn,
		int damageUpgradeTier = 0,
		int rangeUpgradeTier = 0,
		IReadOnlyList<CoreModifier>? abilityModifiers = null)
	{
		if (abilityModifiers is not null)
		{
			foreach (var modifier in abilityModifiers)
			{
				if (!modifier.IsMountedAbilityModifier()
					|| modifier.Value == 0
					|| (modifier.Kind is ECoreModifierKind.AbilityDamagePercent or ECoreModifierKind.SwarmHealingPercent
						or ECoreModifierKind.AbilityHeatGainPercent
						&& modifier.Value <= -100)
					|| (modifier.Kind is ECoreModifierKind.LightningChainFalloffReductionPercent
						or ECoreModifierKind.ProtectionDroneDamageReductionPercent
						or ECoreModifierKind.VoidBombHeatCostReductionPercent
						or ECoreModifierKind.TeleportHeatCostReductionPercent
						or ECoreModifierKind.GoopHeatCostReductionPercent
						or ECoreModifierKind.ProtectionDroneHeatCostReductionPercent
						&& (modifier.Value <= 0 || modifier.Value >= 100)))
					throw new ArgumentException("Invalid mounted ability modifier.", nameof(abilityModifiers));
			}
		}
		Kind = kind;
		MountedOn = mountedOn;
		DamageUpgradeTier = damageUpgradeTier;
		RangeUpgradeTier = rangeUpgradeTier;
		_abilityModifiers = abilityModifiers is { Count: > 0 }
			? Array.AsReadOnly(abilityModifiers.ToArray())
			: Array.Empty<CoreModifier>();
		_spec = ApplyModifiers(AbilitySpec.Create(kind, damageUpgradeTier, rangeUpgradeTier));
	}

	public InstalledAbility(AbilitySpec effectiveSpec, ESpatialOrientation mountedOn)
	{
		ArgumentNullException.ThrowIfNull(effectiveSpec);
		for (var damage = 0; damage <= effectiveSpec.MaxDamageUpgrades; damage++)
		{
			for (var range = 0; range <= effectiveSpec.MaxRangeUpgrades; range++)
			{
				if (AbilitySpec.Create(effectiveSpec.Kind, damage, range) != effectiveSpec)
					continue;

				Kind = effectiveSpec.Kind;
				MountedOn = mountedOn;
				DamageUpgradeTier = damage;
				RangeUpgradeTier = range;
				_abilityModifiers = Array.Empty<CoreModifier>();
				_spec = effectiveSpec;
				return;
			}
		}

		throw new ArgumentException(
			$"Ability spec '{effectiveSpec.Kind}' is not a canonical baseline with valid upgrades.",
			nameof(effectiveSpec));
	}

	public InstalledAbility WithDamageUpgradeTier(int targetTier) =>
		new(Kind, MountedOn, targetTier, RangeUpgradeTier, _abilityModifiers);

	public InstalledAbility WithRangeUpgradeTier(int targetTier) =>
		new(Kind, MountedOn, DamageUpgradeTier, targetTier, _abilityModifiers);

	private InstalledAbility(InstalledAbility ability, decimal heatGenerated, int heatCost)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(heatGenerated);
		ArgumentOutOfRangeException.ThrowIfNegative(heatCost);
		Kind = ability.Kind;
		MountedOn = ability.MountedOn;
		DamageUpgradeTier = ability.DamageUpgradeTier;
		RangeUpgradeTier = ability.RangeUpgradeTier;
		_abilityModifiers = ability._abilityModifiers;
		_spec = ability.Spec with { HeatGenerated = heatGenerated, HeatCost = heatCost };
	}

	internal InstalledAbility WithHeatAmounts(decimal heatGenerated, int heatCost) =>
		new(this, heatGenerated, heatCost);

	public bool Equals(InstalledAbility? other) =>
		other is not null
		&& Kind == other.Kind
		&& MountedOn == other.MountedOn
		&& DamageUpgradeTier == other.DamageUpgradeTier
		&& RangeUpgradeTier == other.RangeUpgradeTier
		&& Spec.HeatGenerated == other.Spec.HeatGenerated
		&& Spec.HeatCost == other.Spec.HeatCost
		&& _abilityModifiers.SequenceEqual(other._abilityModifiers);

	public override int GetHashCode()
	{
		var hash = new HashCode();
		hash.Add(Kind);
		hash.Add(MountedOn);
		hash.Add(DamageUpgradeTier);
		hash.Add(RangeUpgradeTier);
		hash.Add(Spec.HeatGenerated);
		hash.Add(Spec.HeatCost);
		foreach (var modifier in _abilityModifiers)
			hash.Add(modifier);
		return hash.ToHashCode();
	}

	private AbilitySpec ApplyModifiers(AbilitySpec spec)
	{
		var flat = _abilityModifiers
			.Where(modifier => modifier.Kind == ECoreModifierKind.AbilityDamageFlat)
			.Sum(modifier => modifier.Value);
		var damagePercent = _abilityModifiers
			.Where(modifier => modifier.Kind == ECoreModifierKind.AbilityDamagePercent)
			.Aggregate(new PercentStack(), (total, modifier) => total.Add(modifier.Value));
		var heatPercent = _abilityModifiers
			.Where(modifier => modifier.Kind == ECoreModifierKind.AbilityHeatGainPercent)
			.Aggregate(new PercentStack(), (total, modifier) => total.Add(modifier.Value));
		var modified = spec switch
		{
			LightningCannonSpec cannon => ApplyLightningModifiers(cannon, damagePercent.Scale(cannon.Damage + flat)),
			ScrapDroneSwarmSpec swarm => ApplySwarmModifiers(swarm, damagePercent.Scale(swarm.Damage + flat)),
			VoidBombLauncherSpec launcher => ApplyVoidBombModifiers(launcher, damagePercent.Scale(launcher.BlastDamage + flat)),
			RamSpec ram => ApplyRamModifiers(ram, damagePercent.Scale(ram.Damage + flat)),
			HighVelocityRodSpec rod => ApplyRodModifiers(rod, damagePercent.Scale(rod.Damage + flat)),
			StingSpec sting => sting with { Damage = damagePercent.Scale(sting.Damage + flat) },
			RoadsWeDontNeedRoadsSpec jump => ApplyTeleportModifiers(jump),
			GoopGunSpec goop => ApplyGoopModifiers(goop),
			ProtectionDroneSpec drone => ApplyProtectionDroneModifiers(drone),
			_ => spec,
		};
		var damage = modified switch
		{
			VoidBombLauncherSpec launcher => launcher.BlastDamage,
			IAreaDamage area => area.Damage,
			_ => 0,
		};
		if (damage < 0)
			throw new InvalidOperationException($"Ability '{Kind}' has negative damage after core modifiers.");
		modified = modified with { HeatGenerated = modified.HeatGenerated * heatPercent.Multiplier };
		return ApplyHeatCostReduction(modified);
	}

	private AbilitySpec ApplyHeatCostReduction(AbilitySpec spec)
	{
		if (spec.HeatCost <= 0)
			return spec;

		var reduction = new PercentStack();
		foreach (var modifier in _abilityModifiers)
		{
			if (modifier.Kind is not (
				ECoreModifierKind.VoidBombHeatCostReductionPercent
				or ECoreModifierKind.TeleportHeatCostReductionPercent
				or ECoreModifierKind.GoopHeatCostReductionPercent
				or ECoreModifierKind.ProtectionDroneHeatCostReductionPercent))
				continue;
			reduction = reduction.Add(-modifier.Value);
		}

		return spec with { HeatCost = System.Math.Max(1, reduction.Scale(spec.HeatCost)) };
	}

	private LightningCannonSpec ApplyLightningModifiers(LightningCannonSpec cannon, int damage)
	{
		var falloffReduction = new PercentStack();
		var beamRange = 0;
		var chains = 0;
		var chainRange = 0;
		foreach (var modifier in _abilityModifiers)
		{
			switch (modifier.Kind)
			{
				case ECoreModifierKind.LightningBeamRange:
					beamRange += modifier.Value;
					break;
				case ECoreModifierKind.LightningChainCount:
					chains += modifier.Value;
					break;
				case ECoreModifierKind.LightningChainRange:
					chainRange += modifier.Value;
					break;
				case ECoreModifierKind.LightningChainFalloffReductionPercent:
					falloffReduction = falloffReduction.Add(-modifier.Value);
					break;
			}
		}

		var modified = cannon with
		{
			Damage = damage,
			LineLength = cannon.LineLength + beamRange,
			MaxChains = cannon.MaxChains + chains,
			ChainRange = cannon.ChainRange + chainRange,
			ChainFalloffPercentPerHop = falloffReduction.Scale(cannon.ChainFalloffPercentPerHop),
		};
		if (modified.LineLength < 0 || modified.MaxChains < 0 || modified.ChainRange < 0)
			throw new InvalidOperationException("Lightning cannon core modifiers cannot result in negative range or chain count.");
		return modified;
	}

	private VoidBombLauncherSpec ApplyVoidBombModifiers(VoidBombLauncherSpec launcher, int damage)
	{
		var fuel = 0;
		var radius = 0;
		var movement = 0;
		foreach (var modifier in _abilityModifiers)
		{
			switch (modifier.Kind)
			{
				case ECoreModifierKind.VoidBombFuelTurns:
					fuel += modifier.Value;
					break;
				case ECoreModifierKind.VoidBombBlastRadius:
					radius += modifier.Value;
					break;
				case ECoreModifierKind.VoidBombMovementActionPoints:
					movement += modifier.Value;
					break;
			}
		}

		var modified = launcher with
		{
			BlastDamage = damage,
			FuelTurns = launcher.FuelTurns + fuel,
			BlastRadius = launcher.BlastRadius + radius,
			MovementActionPoints = launcher.MovementActionPoints + movement,
		};
		if (modified.FuelTurns < 0 || modified.BlastRadius < 0 || modified.MovementActionPoints < 0)
			throw new InvalidOperationException("Void Bomb core modifiers cannot result in negative fuel, blast radius, or movement AP.");
		return modified;
	}

	private ScrapDroneSwarmSpec ApplySwarmModifiers(ScrapDroneSwarmSpec swarm, int damage)
	{
		var burstRange = 0;
		var uses = 0;
		var healingPercent = new PercentStack();
		foreach (var modifier in _abilityModifiers)
		{
			switch (modifier.Kind)
			{
				case ECoreModifierKind.SwarmHealingPercent:
					healingPercent = healingPercent.Add(modifier.Value);
					break;
				case ECoreModifierKind.SwarmBurstRange:
					burstRange += modifier.Value;
					break;
				case ECoreModifierKind.SwarmUsesPerTurn:
					uses += modifier.Value;
					break;
			}
		}

		var modified = swarm with
		{
			Damage = damage,
			Heal = healingPercent.Scale(swarm.Heal),
			BurstRange = swarm.BurstRange + burstRange,
			UsesPerTurn = swarm.UsesPerTurn + uses,
		};
		if (modified.BurstRange < 0 || modified.UsesPerTurn < 0)
			throw new InvalidOperationException("Scrap Drone Swarm core modifiers cannot result in negative burst range or uses per turn.");
		return modified;
	}

	private RamSpec ApplyRamModifiers(RamSpec ram, int damage)
	{
		var modified = ram with
		{
			Damage = damage,
			Range = ram.Range + ModifierSum(ECoreModifierKind.RamRange),
			UsesPerTurn = ram.UsesPerTurn + ModifierSum(ECoreModifierKind.RamUsesPerTurn),
		};
		if (modified.Range < 0 || modified.UsesPerTurn < 0)
			throw new InvalidOperationException("Ram core modifiers cannot result in negative range or uses per turn.");
		return modified;
	}

	private HighVelocityRodSpec ApplyRodModifiers(HighVelocityRodSpec rod, int damage)
	{
		var modified = rod with
		{
			Damage = damage,
			Range = rod.Range + ModifierSum(ECoreModifierKind.RodRange),
			HullBreachDamagePercent = rod.HullBreachDamagePercent + ModifierSum(ECoreModifierKind.RodHullBreachDamagePercent),
			UsesPerTurn = rod.UsesPerTurn + ModifierSum(ECoreModifierKind.RodUsesPerTurn),
		};
		if (modified.Range < 0 || modified.HullBreachDamagePercent < 0 || modified.UsesPerTurn < 0)
			throw new InvalidOperationException("High Velocity Rod core modifiers cannot result in negative range, hull damage multiplier, or uses per turn.");
		return modified;
	}

	private RoadsWeDontNeedRoadsSpec ApplyTeleportModifiers(RoadsWeDontNeedRoadsSpec jump)
	{
		var modified = jump with
		{
			Range = jump.Range + ModifierSum(ECoreModifierKind.TeleportRange),
		};
		if (modified.Range < 0)
			throw new InvalidOperationException("Teleport core modifiers cannot result in negative range.");
		return modified;
	}

	private GoopGunSpec ApplyGoopModifiers(GoopGunSpec goop)
	{
		var area = ModifierSum(ECoreModifierKind.GoopArea);
		var modified = goop with
		{
			Range = goop.Range + ModifierSum(ECoreModifierKind.GoopRange),
			HalfWidth = goop.HalfWidth + area,
			HalfHeight = goop.HalfHeight + area,
			DurationTicks = goop.DurationTicks + ModifierSum(ECoreModifierKind.GoopDurationTicks),
			RecoilCells = goop.RecoilCells + ModifierSum(ECoreModifierKind.GoopRecoilCells),
		};
		if (modified.Range < 0 || modified.HalfWidth < 0 || modified.HalfHeight < 0
			|| modified.DurationTicks <= 0 || modified.RecoilCells < 0)
			throw new InvalidOperationException("Goop Gun core modifiers must leave nonnegative range, area, and recoil, and a positive duration.");
		return modified;
	}

	private ProtectionDroneSpec ApplyProtectionDroneModifiers(ProtectionDroneSpec drone)
	{
		var reduction = _abilityModifiers
			.Where(modifier => modifier.Kind == ECoreModifierKind.ProtectionDroneDamageReductionPercent)
			.Aggregate(new PercentStack(), (total, modifier) => total.Add(-modifier.Value));
		var modified = drone with
		{
			DamageTakenPercent = reduction.Scale(drone.DamageTakenPercent),
			BuffDurationEndPasses = drone.BuffDurationEndPasses + ModifierSum(ECoreModifierKind.ProtectionDroneDuration),
		};
		if (modified.DamageTakenPercent <= 0 || modified.DamageTakenPercent > 100 || modified.BuffDurationEndPasses <= 0)
			throw new InvalidOperationException("Protection Drone core modifiers must leave positive duration and damage taken between 1% and 100%.");
		return modified;
	}

	private int ModifierSum(ECoreModifierKind kind) =>
		_abilityModifiers.Where(modifier => modifier.Kind == kind).Sum(modifier => modifier.Value);

	public static void EnsureValidOnShip(IReadOnlyList<InstalledAbility> installed)
	{
		ArgumentNullException.ThrowIfNull(installed);
		if (installed.Count == 0)
			return;

		var mounts = new HashSet<AbilityMount>();
		var specs = new Dictionary<EAbilityKind, AbilitySpec>();
		foreach (var ability in installed)
		{
			if (!mounts.Add(ability.Mount))
				throw new ArgumentException(
					$"Ability '{ability.Kind}' is already installed on facet '{ability.MountedOn}'.",
					nameof(installed));

			if (specs.TryGetValue(ability.Kind, out var spec) && spec != ability.Spec)
				throw new ArgumentException(
					$"All mounts of ability '{ability.Kind}' must have identical static properties.",
					nameof(installed));
			specs[ability.Kind] = ability.Spec;
		}
	}
}
