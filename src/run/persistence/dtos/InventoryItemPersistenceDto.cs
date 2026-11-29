namespace GrimSpace.Run.Persistence;

public sealed record InventoryItemPersistenceDto(
	string OwnerId,
	ShipPersistenceDto? Ship,
	CoreItemPersistenceDto? Core);
