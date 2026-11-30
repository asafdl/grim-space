using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Run.Items;

public static class CoreSlotCatalog
{
	private static readonly IReadOnlyList<CoreSlot> MerchantTypes = Array.AsReadOnly<CoreSlot>(
	[
		new(ECoreKind.Shield),
		new(ECoreKind.Generator),
		new(ECoreKind.Weapon, EAbilityKind.ScrapDroneSwarm),
		new(ECoreKind.Weapon, EAbilityKind.LightningCannon),
		new(ECoreKind.Weapon, EAbilityKind.VoidBombLauncher),
		new(ECoreKind.Weapon, EAbilityKind.GoopGun),
		new(ECoreKind.Weapon, EAbilityKind.Ram),
		new(ECoreKind.Weapon, EAbilityKind.HighVelocityRod),
		new(ECoreKind.Weapon, EAbilityKind.RoadsWeDontNeedRoads),
		new(ECoreKind.Weapon, EAbilityKind.ProtectionDrone),
	]);

	private static readonly IReadOnlyList<CoreSlot> GlobalTypes = Array.AsReadOnly(
		MerchantTypes.Where(slot => slot.AbilityKind is null).ToArray());

	public static IReadOnlyList<CoreSlot> MerchantRollableTypes => MerchantTypes;

	public static IReadOnlyList<CoreSlot> RollableTypesFor(EOperatorClassId classId)
	{
		if (!Enum.IsDefined(classId))
			throw new ArgumentOutOfRangeException(nameof(classId), classId, null);
		if (classId == EOperatorClassId.Unclassified)
			return GlobalTypes;

		var classSpecs = Enum.GetValues<EType>()
			.Select(ShipCatalog.SpecFor)
			.Where(spec => spec.ClassId == classId)
			.ToArray();
		if (classSpecs.Length == 0)
			throw new InvalidOperationException($"No chassis define operator class '{classId}'.");

		var abilities = classSpecs
			.SelectMany(spec => spec.Slots)
			.Select(slot => slot.Mount.Kind)
			.ToHashSet();
		var result = MerchantTypes
			.Where(slot => slot.AbilityKind is null || abilities.Contains(slot.AbilityKind.Value))
			.ToArray();
		return Array.AsReadOnly(result);
	}
}
