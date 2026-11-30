using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;
using GrimSpace.Units.Maneuvering;

namespace GrimSpace.Units.Specs;

public sealed class BuzzSpec : ShipSpec
{
	public static BuzzSpec Instance { get; } = new();

	private BuzzSpec()
	{
	}

	public override EType Chassis => EType.Buzz;
	public override EOperatorClassId ClassId => EOperatorClassId.Unclassified;
	public override int Initiative => 60;
	public override int DefaultBaseHullPoints => 50;
	public override ManeuverabilitySpec Maneuverability { get; } =
		ManeuverabilitySpec.StandardShip(4, 2);

	public override FaceShieldPoints DefaultBaseShieldPoints
	{
		get
		{
			var shields = new FaceShieldPoints();
			shields[ESpatialOrientation.Forward] = 150;
			shields[ESpatialOrientation.Retro] = 150;
			shields[ESpatialOrientation.Dorsal] = 150;
			return shields;
		}
	}

	public override IReadOnlyList<WeaponSlot> Slots { get; } =
	[
		new(new(EAbilityKind.Sting, ESpatialOrientation.Retro)),
	];

	internal ShipLoadout LoadoutForSeed(int? seed)
	{
		if (seed is null)
			return NewDefaultLoadout();

		var faces = Enum.GetValues<ESpatialOrientation>()
			.Where(face => face != ESpatialOrientation.Retro)
			.ToArray();
		new Random(seed.Value).Shuffle(faces);
		var shields = new FaceShieldPoints();
		shields[ESpatialOrientation.Retro] = 150;
		foreach (var face in faces.Take(2))
			shields[face] = 150;

		return NewDefaultLoadout() with { BaseShieldPoints = shields };
	}
}
