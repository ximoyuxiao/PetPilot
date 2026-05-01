namespace PetPilot.App.Store;

public sealed record ShopItem(
    string Id,
    ShopItemType Type,
    string DisplayName,
    int Price,
    string? TargetStyleId = null,
    int HungerGain = 0,
    int MoodGain = 0,
    string Description = "",
    bool IsStarterOwned = false,
    string PreviewImagePath = "");
