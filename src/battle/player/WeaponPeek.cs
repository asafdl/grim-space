using GrimSpace.Battle.Abilities;
using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Player;

/// <summary>Published weapon availability for the current human planning snapshot.</summary>
public readonly record struct WeaponPeek(
	bool PortScrapDroneSwarm,
	bool StarboardScrapDroneSwarm,
	bool LightningCannon,
	bool GoopGun,
	IReadOnlySet<ESpatialOrientation> VoidBombMounts,
	bool Ram = false,
	bool HighVelocityRod = false,
	bool Sting = false)
{
	public static WeaponPeek Empty { get; } =
		new(false, false, false, false, new HashSet<ESpatialOrientation>());

	public bool IsKindLegal(EWeaponKind kind) =>
		kind switch
		{
			EWeaponKind.ScrapDroneSwarm => PortScrapDroneSwarm || StarboardScrapDroneSwarm,
			EWeaponKind.LightningCannon => LightningCannon,
			EWeaponKind.GoopGun => GoopGun,
			EWeaponKind.VoidBomb => VoidBombMounts.Count > 0,
			EWeaponKind.Ram => Ram,
			EWeaponKind.HighVelocityRod => HighVelocityRod,
			EWeaponKind.Sting => Sting,
			_ => false,
		};
}
