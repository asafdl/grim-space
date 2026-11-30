using GrimSpace.Components;
using GrimSpace.Presentation;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Tests.Presentation;

[BattleTestSuite]
public sealed class CoreItemPresentationTests
{
	[Theory]
	[InlineData(ECoreKind.Shield, null, "res://assets/ui/items/cores/shield_bubble.png")]
	[InlineData(ECoreKind.Generator, null, "res://assets/ui/items/cores/generator_orb.png")]
	[InlineData(ECoreKind.Weapon, EAbilityKind.LightningCannon, "res://assets/ui/items/cores/lightning_cannon.png")]
	public void IconFor_UsesInventoryPresentationAssets(
		ECoreKind kind,
		EAbilityKind? abilityKind,
		string expectedPath)
	{
		Assert.Equal(expectedPath, CoreItemPresentation.IconFor(new CoreSlot(kind, abilityKind)));
	}

	[Fact]
	public void Create_PreservesCoreIdentityAndModifierPresentation()
	{
		var core = new CoreItem(
			"lightning-core",
			ECoreKind.Weapon,
			1,
			[new CoreModifier(ECoreModifierKind.WeaponDamagePercent, 15)],
			EAbilityKind.LightningCannon);

		var display = CoreItemPresentation.Create(core);

		Assert.Same(core, display.Core);
		Assert.Equal("Lightning Cannon core", display.Name);
		Assert.Equal("res://assets/ui/items/cores/lightning_cannon.png", display.Icon);
		Assert.Equal(1, display.Tier);
		Assert.Equal(
			[new HudTooltipRow("Weapon Damage", "+15%", "Damage")],
			display.Modifiers);
	}

	[Theory]
	[InlineData(1, 0.42f, 1f, 0.52f)]
	[InlineData(2, 0.38f, 0.62f, 1f)]
	[InlineData(3, 0.72f, 0.42f, 1f)]
	[InlineData(4, 1f, 0.82f, 0.28f)]
	public void TierColor_UsesInventoryPalette(int tier, float red, float green, float blue) =>
		Assert.Equal(new CoreTierColor(red, green, blue), CoreItemPresentation.TierColor(tier));

	[Fact]
	public void TierColor_RejectsUnknownTiers() =>
		Assert.Throws<ArgumentOutOfRangeException>(() => CoreItemPresentation.TierColor(5));
}
