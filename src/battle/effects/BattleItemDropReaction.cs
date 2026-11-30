using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Math;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Battle.Effects;

public sealed class BattleItemDropReaction : IEffectReaction<BattleWorld, ActorRuntime>
{
	public IReadOnlyList<IEffect<BattleWorld, ActorRuntime>> React(
		BattleEffectContext context,
		IEffect<BattleWorld, ActorRuntime> effect,
		IReadOnlyList<IRecord> records)
	{
		if (effect is not DamageUnitEffect
			|| records is not [Record<ImpactFacts> { Value: { IsLethal: true } impact }])
			return [];

		var world = context.World;
		if (!world.EngagedShipIds.Contains(impact.TargetId)
			|| !UnitRegistry.For(world).TryGet(impact.TargetId, out var target)
			|| target.Team != ETeam.Enemy
			|| world.PendingItemDrops.Any(drop => drop.TargetId == target.State.Id))
			return [];

		var tier = ShipLoadoutGearTier.FromLoadout(target.State.Loadout, target.State.Type);
		if (!ShipPowerCatalog.TryGet(target.State.Type, tier, out var power))
			return [];

		var tutorialGuarantee = world.DropContext.IsScriptedFirstTutorialBattle
			&& !world.TutorialMinerDropConsumed
			&& target.State.Type == EType.RepurposedMiner;
		var chancePercent = ChancePercentForPower(power.Power);
		if (!tutorialGuarantee
			&& new StableRandom(SeedFor(world, target.State.Id, "battle-item-drop-chance"))
				.NextDouble() >= chancePercent / 100.0)
			return [];

		var classId = ShipCatalog.SpecFor(target.State.Type).ClassId;
		var coreTypes = CoreSlotCatalog.RollableTypesFor(classId);
		var typeRandom = new StableRandom(SeedFor(world, target.State.Id, "battle-item-drop-type"));
		var type = coreTypes[(int)(typeRandom.NextDouble() * coreTypes.Count)];
		var coreId = $"{world.BattleId}.drop.{target.State.Id}";
		var coreSeed = SeedFor(world, target.State.Id, "battle-item-drop-core");
		var core = tutorialGuarantee
			? CoreItemRoller.RollAtTier(coreId, type.Kind, type.AbilityKind, 1, coreSeed)
			: CoreItemRoller.Roll(
				coreId,
				type.Kind,
				type.AbilityKind,
				world.DropContext.CoreProgressionMultiplier,
				coreSeed);
		var fact = new BattleItemDropFact(
			target.State.Id,
			core,
			target.State.Position,
			tutorialGuarantee);
		return [new RecordBattleItemDropEffect(fact)];
	}

	public static int ChancePercentForPower(int power)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(power);
		return (int)System.Math.Min(100L, 10L + 3L * power);
	}

	private static ulong SeedFor(BattleWorld world, string targetId, string purpose) =>
		StableSeedMixer.From(world.DropContext.Seed)
			.Add(world.BattleId)
			.Add(targetId)
			.Add(purpose)
			.Value;
}
