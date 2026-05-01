using System.ComponentModel;
using System.Windows;
using PetPilot.App.ViewModels;

namespace PetPilot.App;

public partial class WardrobeStoreWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private bool _allowClose;

    public WardrobeStoreWindow(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
        Closing += OnWindowClosing;
    }

    public void ShowNear(Window anchor)
    {
        PositionNear(anchor);

        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    public void HideFromUser()
    {
        Hide();
    }

    public void AllowClose()
    {
        _allowClose = true;
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        HideFromUser();
    }

    private void OnHideClick(object sender, RoutedEventArgs e)
    {
        HideFromUser();
    }

    private void OnImportAvatarClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择角色图片",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.webp",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        StoreStatusText.Text = _viewModel.SetCustomAvatarImage(dialog.FileName);
    }

    private void OnClearAvatarClick(object sender, RoutedEventArgs e)
    {
        StoreStatusText.Text = _viewModel.ClearCustomAvatarImage();
    }

    private void OnBuyFoodClick(object sender, RoutedEventArgs e)
    {
        BuySelectedItem(FoodShopItemsList.SelectedItem as ShopItemRow, "请先选择要购买的食物。");
    }

    private void OnBuyClothingClick(object sender, RoutedEventArgs e)
    {
        BuySelectedItem(ClothingShopItemsList.SelectedItem as ShopItemRow, "请先选择要购买的衣服。");
    }

    private void OnBuyHatClick(object sender, RoutedEventArgs e)
    {
        BuySelectedItem(HatShopItemsList.SelectedItem as ShopItemRow, "请先选择要购买的帽子。");
    }

    private void OnBuyScarfClick(object sender, RoutedEventArgs e)
    {
        BuySelectedItem(ScarfShopItemsList.SelectedItem as ShopItemRow, "请先选择要购买的围巾。");
    }

    private void BuySelectedItem(ShopItemRow? item, string emptySelectionMessage)
    {
        if (item is null)
        {
            StoreStatusText.Text = emptySelectionMessage;
            return;
        }

        StoreStatusText.Text = _viewModel.PurchaseShopItem(item.ItemId);
    }

    private void OnEquipThemeClick(object sender, RoutedEventArgs e)
    {
        if (ThemeList.SelectedItem is not WardrobeItemRow item)
        {
            StoreStatusText.Text = "请先选择要装备的衣服。";
            return;
        }

        StoreStatusText.Text = _viewModel.EquipWardrobeItem(item.ItemId);
    }

    private void OnEquipHatClick(object sender, RoutedEventArgs e)
    {
        if (HatList.SelectedItem is not WardrobeItemRow item)
        {
            StoreStatusText.Text = "请先选择要装备的帽子。";
            return;
        }

        StoreStatusText.Text = _viewModel.EquipWardrobeItem(item.ItemId);
    }

    private void OnToggleHatClick(object sender, RoutedEventArgs e)
    {
        StoreStatusText.Text = _viewModel.ToggleHatFromWardrobe();
    }

    private void OnEquipScarfClick(object sender, RoutedEventArgs e)
    {
        if (ScarfList.SelectedItem is not WardrobeItemRow item)
        {
            StoreStatusText.Text = "请先选择要装备的围巾。";
            return;
        }

        StoreStatusText.Text = _viewModel.EquipWardrobeItem(item.ItemId);
    }

    private void OnToggleScarfClick(object sender, RoutedEventArgs e)
    {
        StoreStatusText.Text = _viewModel.ToggleScarfFromWardrobe();
    }

    private void PositionNear(Window anchor)
    {
        var workArea = SystemParameters.WorkArea;
        var preferredLeft = anchor.Left - Width - 12;
        var preferredTop = anchor.Top - 6;
        if (preferredLeft < workArea.Left)
        {
            preferredLeft = anchor.Left + anchor.Width + 12;
        }

        Left = Clamp(preferredLeft, workArea.Left, workArea.Right - Width);
        Top = Clamp(preferredTop, workArea.Top, workArea.Bottom - Height);
    }

    private static double Clamp(double value, double min, double max)
    {
        if (max < min)
        {
            return min;
        }

        if (value < min)
        {
            return min;
        }

        if (value > max)
        {
            return max;
        }

        return value;
    }
}
