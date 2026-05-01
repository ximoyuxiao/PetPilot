using PetPilot.App.Store;
using MediaColor = System.Windows.Media.Color;

namespace PetPilot.App.ViewModels;

public sealed record WardrobeItemRow(
    string ItemId,
    string DisplayName,
    ShopItemType Type,
    string TargetStyleId,
    string PreviewImagePath,
    MediaColor PreviewColor,
    bool IsOwned,
    bool IsEquipped)
{
    public bool HasPreviewImage => !string.IsNullOrWhiteSpace(PreviewImagePath);
    public string StatusText => IsOwned
        ? (IsEquipped ? "已装备" : "已拥有")
        : "未拥有";
}
