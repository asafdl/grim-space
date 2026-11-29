using GrimSpace.Battle.Effects;

namespace GrimSpace.Battle.Statuses;

public sealed class ProtectionDroneBuff : BattleStatus
{
	public int DamageTakenPercent { get; }

	public ProtectionDroneBuff(int damageTakenPercent)
	{
		if (damageTakenPercent is <= 0 or > 100)
			throw new ArgumentOutOfRangeException(nameof(damageTakenPercent));
		DamageTakenPercent = damageTakenPercent;
	}

	public override EStatusPolarity Polarity => EStatusPolarity.Buff;

	public sealed class Rule : DamageRule
	{
		protected override bool Matches(BattleEffectContext context, DamageUnitEffect damage) =>
			damage.Target(context.World).Has<ProtectionDroneBuff>();

		protected override DamageUnitEffect Transform(BattleEffectContext context, DamageUnitEffect damage) =>
			damage.ReduceHit(damage.Target(context.World).StatusOf<ProtectionDroneBuff>()!.DamageTakenPercent);
	}
}
