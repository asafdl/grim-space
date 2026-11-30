using GrimSpace.Run.Items;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Run.Items;

public sealed class CoreSlotCatalogTests
{
	[Fact]
	public void MerchantRollableTypes_ExcludeMinerBayAndPreserveOpeningGlobalSlots()
	{
		var types = CoreSlotCatalog.MerchantRollableTypes;

		Assert.Equal(new CoreSlot(ECoreKind.Shield), types[0]);
		Assert.Equal(new CoreSlot(ECoreKind.Generator), types[1]);
		Assert.DoesNotContain(types, slot => slot.AbilityKind == EAbilityKind.MinerBay);
		Assert.Equal(10, types.Count);
	}

	[Theory]
	[InlineData(
		EOperatorClassId.SpaceRanger,
		EAbilityKind.LightningCannon,
		EAbilityKind.VoidBombLauncher)]
	[InlineData(
		EOperatorClassId.Support,
		EAbilityKind.ScrapDroneSwarm,
		EAbilityKind.ProtectionDrone)]
	[InlineData(EOperatorClassId.Tank, EAbilityKind.GoopGun, EAbilityKind.Ram)]
	[InlineData(
		EOperatorClassId.Rogue,
		EAbilityKind.HighVelocityRod,
		EAbilityKind.RoadsWeDontNeedRoads)]
	public void RollableTypesFor_IncludesGlobalsAndDistinctClassAbilities(
		EOperatorClassId classId,
		EAbilityKind firstAbility,
		EAbilityKind secondAbility)
	{
		var types = CoreSlotCatalog.RollableTypesFor(classId);
		var abilities = types.Where(slot => slot.AbilityKind is not null).ToArray();

		Assert.Equal(
			[new CoreSlot(ECoreKind.Shield), new CoreSlot(ECoreKind.Generator)],
			types.Take(2));
		Assert.Equal(2, abilities.Length);
		Assert.Contains(abilities, slot => slot.AbilityKind == firstAbility);
		Assert.Contains(abilities, slot => slot.AbilityKind == secondAbility);
		Assert.Equal(abilities.Length, abilities.Select(slot => slot.AbilityKind).Distinct().Count());
		Assert.DoesNotContain(abilities, slot => slot.AbilityKind == EAbilityKind.MinerBay);
	}

	[Fact]
	public void RollableTypesFor_UnclassifiedContainsOnlyGlobals()
	{
		Assert.Equal(
			new[] { new CoreSlot(ECoreKind.Shield), new CoreSlot(ECoreKind.Generator) },
			CoreSlotCatalog.RollableTypesFor(EOperatorClassId.Unclassified));
	}

	[Fact]
	public void RollableTypesFor_RejectsInvalidClass()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() =>
			CoreSlotCatalog.RollableTypesFor((EOperatorClassId)999));
	}
}
