using GrimSpace.Units.Enums;

namespace GrimSpace.Units;

public static class UnitTypeSlug
{
	public static string For(EType type) => type switch
	{
		EType.Fighter => "fighter",
		EType.Gunship => "gunship",
		EType.IndustrialGooper => "industrial-gooper",
		EType.Carrier => "carrier",
		EType.RepurposedMiner => "repurposed-miner",
		EType.VoidBomb => "void_bomb",
		EType.Rogue => "rogue",
		EType.Buzz => "buzz",
		_ => throw new ArgumentOutOfRangeException(nameof(type)),
	};
}
