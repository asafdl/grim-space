namespace GrimSpace.Units;

internal readonly record struct PercentStack(int GrowthPercent, decimal ReductionLoss)
{
	public bool IsNeutral => GrowthPercent == 0 && ReductionLoss == 0m;
	public decimal Multiplier => (100m + GrowthPercent) / 100m * (1m - ReductionLoss);

	public PercentStack Add(int value) => value switch
	{
		> 0 => this with { GrowthPercent = GrowthPercent + value },
		< 0 => this with
		{
			ReductionLoss = 1m - (1m - ReductionLoss) * (100m + value) / 100m,
		},
		_ => this,
	};

	public PercentStack Combine(PercentStack other) =>
		new(
			GrowthPercent + other.GrowthPercent,
			1m - (1m - ReductionLoss) * (1m - other.ReductionLoss));

	public int ToPercent() =>
		(int)System.Math.Round(
			((100m + GrowthPercent) * (1m - ReductionLoss)) - 100m,
			MidpointRounding.AwayFromZero);

	public int Scale(int amount) =>
		(int)System.Math.Round(
			amount * (100m + GrowthPercent) / 100m * (1m - ReductionLoss),
			MidpointRounding.AwayFromZero);

	public static PercentStack FromPercent(int percent) =>
		percent >= 0
			? new PercentStack(percent, 0m)
			: new PercentStack(0, -percent / 100m);
}
