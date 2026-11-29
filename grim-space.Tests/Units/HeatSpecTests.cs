using GrimSpace.Units.Heat;

namespace GrimSpace.Tests.Units;

public sealed class HeatSpecTests
{
	[Fact]
	public void StandardParticipatesWithDefaultBudgets()
	{
		var spec = HeatSpec.Standard;

		Assert.True(spec.Participates);
		Assert.Equal(100, spec.Capacity);
		Assert.Equal(100, spec.EffectiveCapacity);
		Assert.Equal(20, spec.ClearPerTurn);
		Assert.Equal(20m, spec.PilotAbilityHeatCost);
	}

	[Fact]
	public void NoneDoesNotParticipate()
	{
		var spec = HeatSpec.None;

		Assert.False(spec.Participates);
		Assert.Null(spec.Capacity);
		Assert.Equal(0, spec.EffectiveCapacity);
	}
}
