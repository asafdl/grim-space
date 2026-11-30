using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Specs;

namespace GrimSpace.Units;

public static class ShipCatalog
{
	public static EType BaselineChassisFor(EOperatorClassId classId) =>
		classId switch
		{
			EOperatorClassId.SpaceRanger => EType.Fighter,
			EOperatorClassId.Support => EType.RepurposedMiner,
			EOperatorClassId.Tank => EType.IndustrialGooper,
			EOperatorClassId.Rogue => EType.Rogue,
			_ => throw new ArgumentOutOfRangeException(nameof(classId), classId, null),
		};

	public static ShipSpec SpecFor(EType chassis) =>
		chassis switch
		{
			EType.Fighter => FighterSpec.Instance,
			EType.Gunship => GunshipSpec.Instance,
			EType.IndustrialGooper => IndustrialGooperSpec.Instance,
			EType.Carrier => CarrierSpec.Instance,
			EType.RepurposedMiner => RepurposedMinerSpec.Instance,
			EType.VoidBomb => VoidBombSpec.Instance,
			EType.Rogue => RogueSpec.Instance,
			EType.Buzz => BuzzSpec.Instance,
			_ => throw new ArgumentOutOfRangeException(nameof(chassis), chassis, null),
		};

	public static ShipLoadout LoadoutForTier(EType chassis, EShipGearTier tier, int? rollSeed = null)
	{
		var baseline = chassis == EType.Buzz
			? BuzzSpec.Instance.LoadoutForSeed(rollSeed)
			: BaselineLoadoutFor(chassis);
		if (tier == EShipGearTier.T0)
			return baseline;

		return ShipLoadoutTierRoller.Roll(chassis, tier, rollSeed, baseline);
	}

	public static ShipLoadout NewRunLoadoutFor(EType chassis) =>
		LoadoutForTier(chassis, EShipGearTier.T0);

	public static ShipLoadout FullFighterLoadout()
	{
		var spec = FighterSpec.Instance;
		var baseline = spec.NewDefaultLoadout();
		return ShipLoadout.Create(
			spec,
			baseline.BaseHullPoints,
			baseline.BaseShieldPoints,
			spec.Slots
				.Select(slot => new InstalledAbility(slot.Mount.Kind, slot.Mount.Facet))
				.ToArray());
	}

	public static ShipInstance CreateInstance(string id, EType chassis) =>
		ShipInstance.FromSpec(id, SpecFor(chassis), LoadoutForTier(chassis, EShipGearTier.T0));

	private static ShipLoadout BaselineLoadoutFor(EType chassis) =>
		chassis switch
		{
			EType.Fighter or EType.Gunship or EType.IndustrialGooper or EType.Carrier or EType.RepurposedMiner or EType.VoidBomb or EType.Rogue =>
				SpecFor(chassis).NewDefaultLoadout(),
			_ => throw new ArgumentOutOfRangeException(nameof(chassis), chassis, null),
		};
}
