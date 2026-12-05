using GrimSpace.Components;

namespace GrimSpace.Battle.Presentation.Ui;

public enum Icon
{
	Damage,
	Crit,
	Heal,
	Hull,
	Shield,
	Regeneration,
	Heat,
	Overdrive,
	Overheat,
	CurrentActionPoints,
	CurrentManeuverPoints,
	Range,
	Cooldown,
	KillReset,
}

// Battle copy keeps Icon.* token names; content model is shared.
public sealed record BattleHudTooltipContent(
	string? Title,
	string Body,
	string? Details = null)
{
	public static BattleHudTooltipContent Plain(string text) =>
		new(null, text);

	public bool Extendable { get; init; }

	public IReadOnlyDictionary<string, HudTooltipContent>? IconTooltips { get; init; }

	public string TriggerText => Title ?? Body;

	public HudTooltipContent ToShared() =>
		new(Title, Body, Details) { Extendable = Extendable, IconTooltips = IconTooltips };

	public static implicit operator HudTooltipContent(BattleHudTooltipContent content) =>
		content.ToShared();
}
