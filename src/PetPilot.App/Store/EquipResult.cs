namespace PetPilot.App.Store;

public sealed record EquipResult(
    bool Success,
    string? ErrorCode,
    string? ErrorMessage,
    InventorySnapshot Inventory);

