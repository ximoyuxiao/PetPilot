using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PetPilot.App.ViewModels;

namespace PetPilot.App;

public partial class ChatWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private bool _allowClose;

    public ChatWindow(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.ChatMessages.CollectionChanged += OnChatMessagesChanged;
        _viewModel.DebugMessages.CollectionChanged += OnDebugMessagesChanged;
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

        _viewModel.OpenChat();
        Activate();
    }

    public void HideFromUser()
    {
        _viewModel.CloseChat();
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
            _viewModel.ChatMessages.CollectionChanged -= OnChatMessagesChanged;
            _viewModel.DebugMessages.CollectionChanged -= OnDebugMessagesChanged;
            return;
        }

        e.Cancel = true;
        HideFromUser();
    }

    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        await _viewModel.SendChatAsync();
    }

    private async void OnChatInputKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter)
        {
            return;
        }

        e.Handled = true;
        await _viewModel.SendChatAsync();
    }

    private async void OnRetryClick(object sender, RoutedEventArgs e)
    {
        await _viewModel.RetryLastFailedChatAsync();
    }

    private void OnHideClick(object sender, RoutedEventArgs e)
    {
        HideFromUser();
    }

    private void PositionNear(Window anchor)
    {
        var workArea = SystemParameters.WorkArea;

        var preferredLeft = anchor.Left + anchor.Width + 10;
        var preferredTop = anchor.Top + 18;

        if (preferredLeft + Width > workArea.Right)
        {
            preferredLeft = anchor.Left - Width - 10;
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

    private void OnChatMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_viewModel.ChatMessages.Count == 0)
        {
            return;
        }

        var last = _viewModel.ChatMessages[^1];
        _ = Dispatcher.InvokeAsync(
            () => TryScrollIntoView(ChatMessagesList, last),
            DispatcherPriority.Background);
    }

    private void OnDebugMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_viewModel.DebugMessages.Count == 0)
        {
            return;
        }

        var last = _viewModel.DebugMessages[^1];
        _ = Dispatcher.InvokeAsync(
            () => TryScrollIntoView(DebugMessagesList, last),
            DispatcherPriority.Background);
    }

    private void TryScrollIntoView(System.Windows.Controls.ListBox listBox, object? item)
    {
        if (item is null || !IsLoaded || !IsVisible || listBox.Items.Count == 0)
        {
            return;
        }

        if (!listBox.Items.Contains(item))
        {
            return;
        }

        try
        {
            listBox.ScrollIntoView(item);
        }
        catch (InvalidOperationException)
        {
            // Ignore transient visual tree/list state races.
        }
        catch (ArgumentException)
        {
            // Ignore item resolution race during rapid updates.
        }
    }
}

