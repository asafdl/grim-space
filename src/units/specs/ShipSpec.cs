using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;
using GrimSpace.Units.Maneuvering;

namespace GrimSpace.Units.Specs;

public abstract class ShipSpec
{
	public abstract EType Chassis { get; }
	public abstract EOperatorClassId ClassId { get; }
	public abstract int Initiative { get; }
	public abstract int DefaultBaseHullPoints { get; }
	public abstract FaceShieldPoints DefaultBaseShieldPoints { get; }
	public virtual int ShieldRegenerationPerTurn => 0;
	public abstract ManeuverabilitySpec Maneuverability { get; }
	public virtual HeatSpec Heat => HeatSpec.Standard;
	public abstract IReadOnlyList<WeaponSlot> Slots { get; }

	public bool Supports(AbilityMount mount) =>
		Slots.Any(slot => slot.Mount == mount);

	public virtual ShipLoadout NewDefaultLoadout() =>
		ShipLoadout.Create(
			this,
			DefaultBaseHullPoints,
			DefaultBaseShieldPoints,
			Slots.Select(slot => new InstalledAbility(slot.Mount.Kind, slot.Mount.Facet)).ToArray());
}
