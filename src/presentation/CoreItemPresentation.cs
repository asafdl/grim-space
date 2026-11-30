using System.Text.RegularExpressions;
using GrimSpace.Components;
using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Presentation;

internal static class CoreItemPresentation
{
    internal const string IconRoot = "res://assets/ui/items/cores/";
    internal sealed record Item(CoreItem Core, string Name, string Icon, int Tier,
        CoreSlot CoreSlot, IReadOnlyList<HudTooltipRow> Modifiers);

    internal static Item Create(CoreItem core)
    {
        var name = core.Kind == ECoreKind.Weapon
            ? Split(core.AbilityKind!.Value.ToString()) + " core"
            : core.Kind + " core";
        var icon = IconFor(new CoreSlot(core.Kind, core.AbilityKind));
        return new Item(core, name, icon, core.Tier, new CoreSlot(core.Kind, core.AbilityKind),
            core.Modifiers.Select(ModifierRow).ToArray());
    }

    internal static string IconFor(CoreSlot slot) =>
        slot.Kind switch
        {
            ECoreKind.Shield when slot.AbilityKind is null => IconRoot + "shield_bubble.png",
            ECoreKind.Generator when slot.AbilityKind is null => IconRoot + "generator_orb.png",
            ECoreKind.Weapon => slot.AbilityKind switch
            {
                EAbilityKind.LightningCannon => IconRoot + "lightning_cannon.png",
                EAbilityKind.VoidBombLauncher => IconRoot + "void_bomb.png",
                EAbilityKind.GoopGun => IconRoot + "goop_gun.png",
                EAbilityKind.Ram => IconRoot + "ram.png",
                EAbilityKind.HighVelocityRod => IconRoot + "high_velocity_rod.png",
                EAbilityKind.RoadsWeDontNeedRoads => IconRoot + "roads_we_dont_need_roads.png",
                EAbilityKind.ProtectionDrone => IconRoot + "protection_drone.png",
                EAbilityKind.ScrapDroneSwarm => IconRoot + "scrap_drone_swarm.png",
                EAbilityKind.MinerBay => "res://assets/ui/abilities/repurposed-miner.svg",
                _ => throw new ArgumentOutOfRangeException(nameof(slot)),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(slot)),
        };

    internal static CoreTierColor TierColor(int tier) =>
        tier switch
        {
            1 => new CoreTierColor(0.42f, 1f, 0.52f),
            2 => new CoreTierColor(0.38f, 0.62f, 1f),
            3 => new CoreTierColor(0.72f, 0.42f, 1f),
            4 => new CoreTierColor(1f, 0.82f, 0.28f),
            _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown core tier."),
        };

    internal static string PriceLine(ResourceBundle cost)
    {
        cost.TryGet(ResourceId.Credits, out var credits);
        cost.TryGet(ResourceId.ScrapAlloy, out var alloy);
        cost.TryGet(ResourceId.IndustrialCore, out var cores);
        return $"{credits} [icon: Credits]  {alloy} [icon: ScrapAlloy]  {cores} [icon: IndustrialCore]";
    }

    private static HudTooltipRow ModifierRow(CoreModifier modifier)
    {
        var kind = modifier.Kind.ToString();
        var percent = kind.EndsWith("Percent", StringComparison.Ordinal);
        var label = Split(percent ? kind[..^7] : kind);
        var icon = kind.StartsWith("Shield", StringComparison.Ordinal) ? "Shield"
            : kind.StartsWith("Hull", StringComparison.Ordinal) ? "Hull"
            : kind.Contains("Heat", StringComparison.Ordinal) ? "Heat"
            : kind.Contains("Damage", StringComparison.Ordinal) ? "Damage" : null;
        return new HudTooltipRow(label,
            $"{modifier.Value:+0;-0}{(percent ? "%" : "")}", icon);
    }

    private static string Split(string name) => Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
}

internal readonly record struct CoreTierColor(float Red, float Green, float Blue);
