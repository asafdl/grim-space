using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Run.Items;

public enum ECoreKind
{
	Weapon,
	Shield,
	Generator,
}

public readonly record struct CoreSlot(ECoreKind Kind, EAbilityKind? AbilityKind = null);

public sealed class CoreItem : IItem
{
	private readonly IReadOnlyList<CoreModifier> _modifiers;

	public string Id { get; }
	public ECoreKind Kind { get; }
	public int Tier { get; }
	public EAbilityKind? AbilityKind { get; }
	public IReadOnlyList<CoreModifier> Modifiers => _modifiers;

	public CoreItem(
		string id,
		ECoreKind kind,
		int tier,
		IReadOnlyList<CoreModifier> modifiers,
		EAbilityKind? abilityKind = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(id);
		ArgumentNullException.ThrowIfNull(modifiers);
		if (!Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tier);

		if (kind == ECoreKind.Weapon)
		{
			if (abilityKind is null || !Enum.IsDefined(abilityKind.Value))
				throw new ArgumentException("Weapon cores require a valid ability kind.", nameof(abilityKind));
		}
		else if (abilityKind is not null)
		{
			throw new ArgumentException("Only weapon cores may specify an ability kind.", nameof(abilityKind));
		}

		if (modifiers.Count == 0)
			throw new ArgumentException("Core items require at least one modifier.", nameof(modifiers));
		if (modifiers.Count != tier)
			throw new ArgumentException(
				$"Tier {tier} cores must contain exactly {tier} modifiers.",
				nameof(modifiers));

		foreach (var modifier in modifiers)
			EnsureModifierValueValid(modifier);

		Id = id;
		Kind = kind;
		Tier = tier;
		AbilityKind = abilityKind;
		_modifiers = Array.AsReadOnly(modifiers.ToArray());
	}

	public CoreItem Clone() =>
		new(Id, Kind, Tier, _modifiers, AbilityKind);

	IItem IItem.Clone() => Clone();

	public bool Matches(CoreItem other) =>
		other is not null
		&& string.Equals(Id, other.Id, StringComparison.Ordinal)
		&& Kind == other.Kind
		&& Tier == other.Tier
		&& AbilityKind == other.AbilityKind
		&& _modifiers.SequenceEqual(other._modifiers);

	private static void EnsureModifierValueValid(CoreModifier modifier)
	{
		if (!Enum.IsDefined(modifier.Kind))
			throw new ArgumentOutOfRangeException(nameof(modifier), modifier.Kind, null);

		if (modifier.Value == 0)
			throw new ArgumentOutOfRangeException(nameof(modifier), "Core modifier values cannot be zero.");
		if (modifier.Kind is ECoreModifierKind.LightningChainFalloffReductionPercent
			or ECoreModifierKind.ProtectionDroneDamageReductionPercent
			&& (modifier.Value <= 0 || modifier.Value >= 100))
			throw new ArgumentOutOfRangeException(
				nameof(modifier),
				"Reduction must be greater than zero and less than 100%.");
		if ((modifier.Kind is ECoreModifierKind.WeaponDamageUpgradeTier
			or ECoreModifierKind.WeaponRangeUpgradeTier)
			&& modifier.Value < 0)
			throw new ArgumentOutOfRangeException(nameof(modifier), "Weapon upgrade tiers cannot be negative.");
		if ((modifier.Kind is ECoreModifierKind.ShieldPercent
			or ECoreModifierKind.HullPercent
			or ECoreModifierKind.HeatCapacityPercent
			or ECoreModifierKind.HeatRecoveryPercent
			or ECoreModifierKind.OverdriveDamagePercent
			or ECoreModifierKind.WeaponDamagePercent
			or ECoreModifierKind.AbilityDamagePercent
			or ECoreModifierKind.HeatGainPercent
			or ECoreModifierKind.AbilityHeatGainPercent
			or ECoreModifierKind.MovementHeatGainPercent
			or ECoreModifierKind.ManeuverHeatGainPercent
			or ECoreModifierKind.SwarmHealingPercent)
			&& modifier.Value <= -100)
			throw new ArgumentOutOfRangeException(
				nameof(modifier),
				"Percent reductions must be less than 100%.");
	}
}
