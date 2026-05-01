namespace PetPilot.App.Store;

public interface IShopCatalogService
{
    IReadOnlyList<ShopItem> Items { get; }
    string DefaultFoodItemId { get; }
    IReadOnlyCollection<string> StarterOwnedItemIds { get; }
    ShopItem? GetById(string? id);
    IReadOnlyList<ShopItem> GetByType(ShopItemType type);
}

