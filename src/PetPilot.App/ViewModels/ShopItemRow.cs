using PetPilot.App.Store;
using MediaColor = System.Windows.Media.Color;

namespace PetPilot.App.ViewModels;

public sealed record ShopItemRow(
    string ItemId,
    ShopItemType Type,
    string DisplayName,
    int Price,
    string Description,
    int HungerGain,
    int MoodGain,
    string PreviewImagePath,
    MediaColor PreviewColor,
    bool IsOwned,
    int InventoryCount)
{
    public bool CanBuy => Type == ShopItemType.Food || !IsOwned;
    public bool HasPreviewImage => !string.IsNullOrWhiteSpace(PreviewImagePath);

    public string OwnershipText => Type == ShopItemType.Food
        ? $"库存 {InventoryCount}"
        : (IsOwned ? "已拥有" : "未拥有");

    public string DisplayDescription => Type == ShopItemType.Food
        ? BuildFoodDescription()
        : Description;

    private string BuildFoodDescription()
    {
        var effect = $"效果：饱腹 +{HungerGain}，心情 +{MoodGain}";
        if (string.IsNullOrWhiteSpace(Description))
        {
            return effect;
        }

        return $"{effect}。{Description}";
    }
}
