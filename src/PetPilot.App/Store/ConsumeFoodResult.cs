namespace PetPilot.App.Store;

public sealed record ConsumeFoodResult(
    bool Success,
    string? ErrorCode,
    string? ErrorMessage,
    int HungerGain,
    int MoodGain,
    InventorySnapshot Inventory);

