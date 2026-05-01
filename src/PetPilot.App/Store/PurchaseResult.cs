namespace PetPilot.App.Store;

public sealed record PurchaseResult(
    bool Success,
    string? ErrorCode,
    string? ErrorMessage,
    int Coins,
    InventorySnapshot Inventory);

