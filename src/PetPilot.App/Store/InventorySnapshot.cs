namespace PetPilot.App.Store;

public sealed record InventorySnapshot(
    IReadOnlyDictionary<string, int> FoodInventory,
    IReadOnlyCollection<string> OwnedItemIds,
    string EquippedThemeId,
    string EquippedHatStyleId,
    string EquippedScarfStyleId)
{
    public static InventorySnapshot Empty { get; } = new(
        FoodInventory: new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
        OwnedItemIds: Array.Empty<string>(),
        EquippedThemeId: "golden",
        EquippedHatStyleId: "classic",
        EquippedScarfStyleId: "classic");
}

