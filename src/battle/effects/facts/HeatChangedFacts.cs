using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Battle.Effects;

public enum EHeatChangeReason
{
	None = 0,
	Spend = 1,
	KillRefund = 2,
}

public readonly record struct HeatChangedFacts(
	string ActorId,
	int Heat,
	bool Overdrive,
	bool Overheat,
	EHeatChangeReason Reason = EHeatChangeReason.None,
	AbilityMount? Mount = null,
	int Delta = 0,
	int? PendingHeatRefund = null);
