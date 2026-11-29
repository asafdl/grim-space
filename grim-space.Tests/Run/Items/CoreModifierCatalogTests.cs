using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Enums;

namespace GrimSpace.Tests.Run.Items;

public sealed class CoreModifierCatalogTests
{
	[Fact]
	public void RollableModifierBandsProduceValidCombatConfigurations()
	{
		foreach (var chassis in Enum.GetValues<EType>())
		{
			var ship = ShipInstance.FromCatalog("ship", chassis);
			var slots = ship.Spec.Slots.Select(slot => new CoreSlot(ECoreKind.Weapon, slot.Mount.Kind))
				.Distinct()
				.Append(new CoreSlot(ECoreKind.Shield))
				.Append(new CoreSlot(ECoreKind.Generator));
			foreach (var slot in slots)
			{
				var pool = slot.AbilityKind is { } ability
					? CoreModifierCatalog.RollableWeaponModifiersFor(ability)
					: CoreModifierCatalog.RollableModifiersFor(slot.Kind);
				Assert.True(pool.Count >= 4);
				Assert.Equal(pool.Count, pool.Select(roll => roll.Kind).Distinct().Count());
				foreach (var roll in pool)
				{
					Assert.True(roll.Weight > 0);
					var (minimum, maximum) = CoreModifierCatalog.ValueBandFor(roll.Kind);
					Assert.True(minimum <= maximum);
					foreach (var value in new[] { minimum, maximum })
					{
						var core = new CoreItem("core", slot.Kind, 1, [new CoreModifier(roll.Kind, value)], slot.AbilityKind);
						var configuration = ship.WithCoreAtSlot(slot, core).CreateCombatConfiguration();
						Assert.NotNull(configuration);
					}
				}
			}
		}
	}
}
