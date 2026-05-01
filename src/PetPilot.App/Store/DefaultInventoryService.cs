namespace PetPilot.App.Store;

public sealed class DefaultInventoryService : IInventoryService
{
    public InventorySnapshot EnsureStarterOwned(InventorySnapshot current, IReadOnlyCollection<string> starterOwnedItemIds)
    {
        var mutable = ToMutable(current);
        foreach (var itemId in starterOwnedItemIds)
        {
            if (!string.IsNullOrWhiteSpace(itemId))
            {
                mutable.OwnedItemIds.Add(itemId.Trim());
            }
        }

        return ToSnapshot(mutable);
    }

    public PurchaseResult Purchase(InventorySnapshot current, ShopItem item, int currentCoins)
    {
        var coins = Math.Max(0, currentCoins);
        if (coins < item.Price)
        {
            return new PurchaseResult(
                Success: false,
                ErrorCode: "insufficient_coins",
                ErrorMessage: "金币不足，无法购买。",
                Coins: coins,
                Inventory: current);
        }

        var mutable = ToMutable(current);
        if (item.Type == ShopItemType.Food)
        {
            var foodCount = mutable.FoodInventory.TryGetValue(item.Id, out var existing) ? existing : 0;
            mutable.FoodInventory[item.Id] = foodCount + 1;
            return new PurchaseResult(
                Success: true,
                ErrorCode: null,
                ErrorMessage: null,
                Coins: coins - item.Price,
                Inventory: ToSnapshot(mutable));
        }

        if (mutable.OwnedItemIds.Contains(item.Id))
        {
            return new PurchaseResult(
                Success: false,
                ErrorCode: "already_owned",
                ErrorMessage: "该外观已拥有，无需重复购买。",
                Coins: coins,
                Inventory: current);
        }

        mutable.OwnedItemIds.Add(item.Id);
        return new PurchaseResult(
            Success: true,
            ErrorCode: null,
            ErrorMessage: null,
            Coins: coins - item.Price,
            Inventory: ToSnapshot(mutable));
    }

    public ConsumeFoodResult ConsumeFood(InventorySnapshot current, ShopItem foodItem)
    {
        if (foodItem.Type != ShopItemType.Food)
        {
            return new ConsumeFoodResult(
                Success: false,
                ErrorCode: "invalid_food_item",
                ErrorMessage: "物品类型不是食物。",
                HungerGain: 0,
                MoodGain: 0,
                Inventory: current);
        }

        var mutable = ToMutable(current);
        var currentCount = mutable.FoodInventory.TryGetValue(foodItem.Id, out var count) ? count : 0;
        if (currentCount <= 0)
        {
            return new ConsumeFoodResult(
                Success: false,
                ErrorCode: "food_out_of_stock",
                ErrorMessage: "当前食物库存不足。",
                HungerGain: 0,
                MoodGain: 0,
                Inventory: current);
        }

        if (currentCount == 1)
        {
            mutable.FoodInventory.Remove(foodItem.Id);
        }
        else
        {
            mutable.FoodInventory[foodItem.Id] = currentCount - 1;
        }

        return new ConsumeFoodResult(
            Success: true,
            ErrorCode: null,
            ErrorMessage: null,
            HungerGain: foodItem.HungerGain,
            MoodGain: foodItem.MoodGain,
            Inventory: ToSnapshot(mutable));
    }

    public EquipResult Equip(InventorySnapshot current, ShopItem item)
    {
        if (item.Type == ShopItemType.Food)
        {
            return new EquipResult(
                Success: false,
                ErrorCode: "food_not_equipable",
                ErrorMessage: "食物不能装备。",
                Inventory: current);
        }

        var mutable = ToMutable(current);
        if (!mutable.OwnedItemIds.Contains(item.Id))
        {
            return new EquipResult(
                Success: false,
                ErrorCode: "item_not_owned",
                ErrorMessage: "尚未拥有该外观，请先购买。",
                Inventory: current);
        }

        var targetStyleId = string.IsNullOrWhiteSpace(item.TargetStyleId) ? item.Id : item.TargetStyleId.Trim();
        switch (item.Type)
        {
            case ShopItemType.Theme:
                mutable.EquippedThemeId = targetStyleId;
                break;
            case ShopItemType.Hat:
                mutable.EquippedHatStyleId = targetStyleId;
                break;
            case ShopItemType.Scarf:
                mutable.EquippedScarfStyleId = targetStyleId;
                break;
            default:
                return new EquipResult(
                    Success: false,
                    ErrorCode: "unsupported_type",
                    ErrorMessage: "不支持的装备类型。",
                    Inventory: current);
        }

        return new EquipResult(
            Success: true,
            ErrorCode: null,
            ErrorMessage: null,
            Inventory: ToSnapshot(mutable));
    }

    private static MutableInventoryState ToMutable(InventorySnapshot snapshot)
    {
        var foodInventory = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (itemId, count) in snapshot.FoodInventory)
        {
            if (!string.IsNullOrWhiteSpace(itemId) && count > 0)
            {
                foodInventory[itemId.Trim()] = count;
            }
        }

        var ownedItemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var itemId in snapshot.OwnedItemIds)
        {
            if (!string.IsNullOrWhiteSpace(itemId))
            {
                ownedItemIds.Add(itemId.Trim());
            }
        }

        return new MutableInventoryState
        {
            FoodInventory = foodInventory,
            OwnedItemIds = ownedItemIds,
            EquippedThemeId = NormalizeId(snapshot.EquippedThemeId, "golden"),
            EquippedHatStyleId = NormalizeId(snapshot.EquippedHatStyleId, "classic"),
            EquippedScarfStyleId = NormalizeId(snapshot.EquippedScarfStyleId, "classic"),
        };
    }

    private static InventorySnapshot ToSnapshot(MutableInventoryState mutable)
    {
        return new InventorySnapshot(
            FoodInventory: new Dictionary<string, int>(mutable.FoodInventory, StringComparer.OrdinalIgnoreCase),
            OwnedItemIds: mutable.OwnedItemIds.ToArray(),
            EquippedThemeId: NormalizeId(mutable.EquippedThemeId, "golden"),
            EquippedHatStyleId: NormalizeId(mutable.EquippedHatStyleId, "classic"),
            EquippedScarfStyleId: NormalizeId(mutable.EquippedScarfStyleId, "classic"));
    }

    private static string NormalizeId(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    private sealed class MutableInventoryState
    {
        public required Dictionary<string, int> FoodInventory { get; init; }
        public required HashSet<string> OwnedItemIds { get; init; }
        public required string EquippedThemeId { get; set; }
        public required string EquippedHatStyleId { get; set; }
        public required string EquippedScarfStyleId { get; set; }
    }
}
