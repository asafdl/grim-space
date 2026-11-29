using GrimSpace.Run.Items;

namespace GrimSpace.Run.Persistence;

public sealed record MountedCorePersistenceDto(
	CoreSlot Slot,
	CoreItemPersistenceDto Core);
