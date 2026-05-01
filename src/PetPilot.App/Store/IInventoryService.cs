namespace PetPilot.App.Store;

public interface IInventoryService
{
    InventorySnapshot EnsureStarterOwned(InventorySnapshot current, IReadOnlyCollection<string> starterOwnedItemIds);
    PurchaseResult Purchase(InventorySnapshot current, ShopItem item, int currentCoins);
    ConsumeFoodResult ConsumeFood(InventorySnapshot current, ShopItem foodItem);
    EquipResult Equip(InventorySnapshot current, ShopItem item);
}

