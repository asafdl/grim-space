namespace GrimSpace.World.StarSystem.Units;

public static class UnitDefaults
{
	private const double AmbientTrafficSpeedScale = 0.7;

	public static double SpeedPerTick(EType type)
	{
		var speed = type switch
		{
			EType.MiningBarge => 5,
			EType.RefineryHauler => 6,
			EType.ExportFreighter => 5,
			EType.ComplianceVessel => 7,
			EType.CargoShuttle => 4,
			EType.ServiceVessel => 5,
			EType.PlayerFleet => 6,
			EType.PirateFleet => 5,
			EType.RepurposedMiner => 6,
			_ => throw new ArgumentOutOfRangeException(nameof(type), type, "No default speed for unit type."),
		};
		return type is EType.PlayerFleet or EType.PirateFleet or EType.RepurposedMiner
			? speed
			: speed * AmbientTrafficSpeedScale;
	}

	public static double PatrolSpeedPerTick(EType type) =>
		type == EType.PirateFleet ? 3 : SpeedPerTick(type);

	public static double EngageRadius(EType type) =>
		type switch
		{
			EType.PlayerFleet => 6,
			EType.PirateFleet => 6,
			_ => 4,
		};

	public static double VisionRadius(EType type) => 120;
}
