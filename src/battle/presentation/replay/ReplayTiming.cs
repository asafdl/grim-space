using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Core.Actions;

namespace GrimSpace.Battle.Presentation.Replay;

internal static class ReplayTiming
{
	public const double MoveStepSeconds = 0.14;
	public const double CruiseMoveStepSeconds = 0.1125;
	/// <summary>Experiment knob. Scales enemy-phase move, turn, and impact beats. 1 restores the old timing.</summary>
	public const double EnemyPace = 1.6;
	public const double EnemyActivationHoldSeconds = 0.45;
	public const double OrientationSeconds = 0.12;
	public const double ImpactPauseSeconds = 0.52;
	public const double WeaponBurstSeconds = 0.48;
	public const double DeathExplosionSeconds = 1.25;
	public const double FiringBeatSeconds = 0.30;

	internal static double AtSpeed(double seconds, double speed)
	{
		if (!double.IsFinite(speed) || speed <= 0)
			throw new ArgumentOutOfRangeException(nameof(speed));
		return seconds / speed;
	}

	internal static double RemainingFiringBeat(double elapsedSeconds) =>
		System.Math.Max(0, FiringBeatSeconds - elapsedSeconds);

	internal static double ImpactPause(
		ImpactFacts impact, IAction? action, double firingElapsedSeconds, double pace)
	{
		if (impact.IsLethal)
			return (ImpactPauseSeconds + DeathExplosionSeconds) * pace;

		var isShotImpact = action?.ActorId == impact.SourceId && (action, impact.Cause) is
			(StingAction, EImpactCause.Sting)
			or (HighVelocityRodAction, EImpactCause.HighVelocityRod)
			or (LightningCannonAction, EImpactCause.LightningCannonBurst)
			or (ScrapDroneSwarmAction, EImpactCause.ScrapDroneSwarmBurst);
		return isShotImpact ? RemainingFiringBeat(firingElapsedSeconds) : ImpactPauseSeconds * pace;
	}
}
