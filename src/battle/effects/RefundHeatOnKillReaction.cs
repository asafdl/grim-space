using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Battle.Effects;

public sealed class RefundHeatOnKillReaction : IEffectReaction<BattleWorld, ActorRuntime>
{
	public IReadOnlyList<IEffect<BattleWorld, ActorRuntime>> React(
		BattleEffectContext context,
		IEffect<BattleWorld, ActorRuntime> effect,
		IReadOnlyList<IRecord> records)
	{
		if (effect is not DamageUnitEffect
			|| records is not [Record<ImpactFacts> { Value: { IsLethal: true } impact }])
			return [];

		return KillCredit.Credited(context.World, impact)
			.Where(state => !state.Overheat)
			.SelectMany(state => state.Loadout.InstalledAbilities
				.Where(installed => installed.Spec.RefundsHeatOnKill
					&& state.MountRuntimeFor(installed.Mount).PendingHeatRefund > 0)
				.Select(installed => new RefundHeatOnKillEffect(state.Id, installed.Mount)))
			.ToArray();
	}
}
