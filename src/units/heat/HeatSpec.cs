namespace GrimSpace.Units.Heat;

public sealed class HeatSpec
{
	public const int DefaultAbilityHeat = 20;
	public const int DefaultActionPointHeat = 10;
	public const int DefaultManeuverPointHeat = 5;

	public int? Capacity { get; }
	public int ClearPerTurn { get; }
	public decimal PilotAbilityHeatCost { get; }

	public bool Participates => Capacity is > 0;

	public int EffectiveCapacity => Capacity is > 0 ? Capacity.Value : 0;

	public HeatSpec(int? capacity, int clearPerTurn, decimal pilotAbilityHeatCost = DefaultAbilityHeat)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(clearPerTurn);
		ArgumentOutOfRangeException.ThrowIfNegative(pilotAbilityHeatCost);
		if (capacity is < 0)
			throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity cannot be negative.");

		Capacity = capacity;
		ClearPerTurn = clearPerTurn;
		PilotAbilityHeatCost = pilotAbilityHeatCost;
	}

	public static HeatSpec Standard { get; } = new(100, 20);

	public static HeatSpec None { get; } = new(null, 0);
}
