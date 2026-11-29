using GrimSpace.Run.Items;
using GrimSpace.Units;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Run.Persistence;

public sealed record CoreItemPersistenceDto(
	string Id,
	ECoreKind Kind,
	int Tier,
	EAbilityKind? AbilityKind,
	IReadOnlyList<CoreModifier> Modifiers);
