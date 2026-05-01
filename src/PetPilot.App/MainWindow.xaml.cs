using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PetPilot.App.ViewModels;
using DrawingPoint = System.Drawing.Point;
using FormsScreen = System.Windows.Forms.Screen;

namespace PetPilot.App;

public partial class MainWindow : Window
{
    private const double InitialRightPadding = 20;
    private const double InitialBottomPadding = 30;
    private const double MinEdgePadding = 10;
    private const double WanderHorizontalRange = 48;
    private const double WanderVerticalRange = 20;
    private const double ParkingSnapTolerance = 2;
    private const double DragStartThreshold = 4.5;
    private static readonly TimeSpan PetStrokeInterval = TimeSpan.FromMilliseconds(220);
    private const int WanderAnimationDurationMs = 900;
    private const int ParkingAnimationDurationMs = 260;
    private static readonly string[] PettingCursorCandidates =
    [
        @"C:\Windows\Cursors\person_i.cur",
        @"C:\Windows\Cursors\person.cur",
        @"C:\Windows\Cursors\aero_person.cur",
        @"C:\Windows\Cursors\aero_person_l.cur",
    ];
    private readonly DispatcherTimer _wanderTimer = new();
    private readonly DispatcherTimer _petActionHideTimer = new();
    private readonly Random _random = new();
    private readonly System.Windows.Input.Cursor _pettingCursor;
    private ChatWindow? _chatWindow;
    private WardrobeStoreWindow? _wardrobeStoreWindow;
    private bool _allowClose;
    private bool _hasHomePosition;
    private bool _isPetPointerDown;
    private bool _didDragPetWindow;
    private bool _didPetWhilePointerDown;
    private bool _isWorkAnimationRunning;
    private MainWindowViewModel? _boundViewModel;
    private DateTimeOffset _lastPetStrokeAt = DateTimeOffset.MinValue;
    private System.Windows.Point _petPointerDownScreenDip;
    private double _homeLeft;
    private double _homeTop;

    public MainWindow()
    {
        InitializeComponent();
        Closing += OnWindowClosing;
        DataContextChanged += OnDataContextChanged;
        _pettingCursor = LoadCursorFromCandidates(PettingCursorCandidates) ?? System.Windows.Input.Cursors.Hand;

        _wanderTimer.Interval = TimeSpan.FromSeconds(6);
        _wanderTimer.Tick += OnWanderTick;
        _petActionHideTimer.Interval = TimeSpan.FromMilliseconds(220);
        _petActionHideTimer.Tick += OnPetActionHideTick;
    }

    public void AllowClose()
    {
        _allowClose = true;
        if (_chatWindow is not null)
        {
            _chatWindow.AllowClose();
            _chatWindow.Close();
            _chatWindow = null;
        }

        if (_wardrobeStoreWindow is not null)
        {
            _wardrobeStoreWindow.AllowClose();
            _wardrobeStoreWindow.Close();
            _wardrobeStoreWindow = null;
        }
    }

    public void SummonNearScreenPoint(DrawingPoint screenPoint)
    {
        if (!IsVisible)
        {
            Show();
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var dipX = screenPoint.X / dpi.DpiScaleX;
        var dipY = screenPoint.Y / dpi.DpiScaleY;

        var workArea = SystemParameters.WorkArea;
        var targetLeft = Clamp(dipX + 18, workArea.Left, workArea.Right - Width);
        var targetTop = Clamp(dipY - Height / 2, workArea.Top, workArea.Bottom - Height);

        AnimatePosition(targetLeft, targetTop, 500);
        Activate();
    }

    public void OpenChatPanel()
    {
        if (!IsVisible)
        {
            Show();
        }

        ShowChatWindow();
        Activate();
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        BindViewModelEvents(ViewModel);

        var workArea = SystemParameters.WorkArea;
        Left = Clamp(workArea.Right - Width - InitialRightPadding, workArea.Left + MinEdgePadding, workArea.Right - Width - MinEdgePadding);
        Top = Clamp(workArea.Bottom - Height - InitialBottomPadding, workArea.Top + MinEdgePadding, workArea.Bottom - Height - MinEdgePadding);
        CaptureHomePosition();

        Show();
        Activate();
        _wanderTimer.Start();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            _wanderTimer.Stop();
            _petActionHideTimer.Stop();
            if (_chatWindow is not null)
            {
                _chatWindow.AllowClose();
                _chatWindow.Close();
                _chatWindow = null;
            }
            if (_wardrobeStoreWindow is not null)
            {
                _wardrobeStoreWindow.AllowClose();
                _wardrobeStoreWindow.Close();
                _wardrobeStoreWindow = null;
            }
            return;
        }

        e.Cancel = true;
        _chatWindow?.HideFromUser();
        _wardrobeStoreWindow?.HideFromUser();
        Hide();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        BindViewModelEvents(e.NewValue as MainWindowViewModel);
    }

    private void OnPetMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement fe && !_isPetPointerDown)
        {
            fe.Cursor = _pettingCursor;
        }
    }

    private void OnPetMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement fe && !_isPetPointerDown)
        {
            fe.Cursor = System.Windows.Input.Cursors.Arrow;
        }
    }

    private void OnPetMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not UIElement element)
        {
            return;
        }

        _isPetPointerDown = true;
        _didDragPetWindow = false;
        _didPetWhilePointerDown = false;
        _petPointerDownScreenDip = PointToScreen(e.GetPosition(this));
        if (sender is FrameworkElement fe)
        {
            fe.Cursor = _pettingCursor;
        }
        _ = element.CaptureMouse();
        e.Handled = true;
    }

    private void OnPetMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isPetPointerDown || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = PointToScreen(e.GetPosition(this));
        var deltaX = Math.Abs(current.X - _petPointerDownScreenDip.X);
        var deltaY = Math.Abs(current.Y - _petPointerDownScreenDip.Y);
        if (!_didDragPetWindow && deltaX < DragStartThreshold && deltaY < DragStartThreshold)
        {
            TryPetWhilePointerDown();
            e.Handled = true;
            return;
        }

        _didDragPetWindow = true;
        if (sender is UIElement element && element.IsMouseCaptured)
        {
            element.ReleaseMouseCapture();
        }
        if (sender is FrameworkElement dragElement)
        {
            dragElement.Cursor = System.Windows.Input.Cursors.SizeAll;
        }

        try
        {
            DragMove();
            CaptureHomePosition();
        }
        catch (InvalidOperationException)
        {
            // Ignore transient drag state races.
        }
        finally
        {
            _isPetPointerDown = false;
            if (sender is FrameworkElement restoreElement)
            {
                restoreElement.Cursor = _pettingCursor;
            }
        }

        e.Handled = true;
    }

    private void OnPetMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPetPointerDown)
        {
            return;
        }

        if (sender is UIElement element && element.IsMouseCaptured)
        {
            element.ReleaseMouseCapture();
        }
        if (sender is FrameworkElement fe)
        {
            fe.Cursor = _pettingCursor;
        }

        var shouldTapReact = !_didDragPetWindow && !_didPetWhilePointerDown;
        _isPetPointerDown = false;
        _didDragPetWindow = false;
        _didPetWhilePointerDown = false;
        if (shouldTapReact)
        {
            ViewModel?.ReactToPetTap();
        }

        e.Handled = true;
    }

    private void TryPetWhilePointerDown()
    {
        var now = DateTimeOffset.Now;
        if ((now - _lastPetStrokeAt) < PetStrokeInterval)
        {
            return;
        }

        _lastPetStrokeAt = now;
        _didPetWhilePointerDown = true;
        ViewModel?.ReactToPetTap();
    }
    private static System.Windows.Input.Cursor? LoadCursorFromCandidates(IEnumerable<string> candidates)
    {
        foreach (var candidate in candidates)
        {
            try
            {
                if (!File.Exists(candidate))
                {
                    continue;
                }

                using var stream = File.OpenRead(candidate);
                return new System.Windows.Input.Cursor(stream);
            }
            catch
            {
                // Ignore invalid cursor files and try next candidate.
            }
        }

        return null;
    }
    private void OnWanderTick(object? sender, EventArgs e)
    {
        if (!IsVisible)
        {
            return;
        }

        var workArea = SystemParameters.WorkArea;

        if (ShouldPauseWander())
        {
            ParkToHomePosition(workArea);
            return;
        }

        EnsureHomePositionInWorkArea(workArea);

        var minLeft = Clamp(_homeLeft - WanderHorizontalRange, workArea.Left, workArea.Right - Width);
        var maxLeft = Clamp(_homeLeft + WanderHorizontalRange, workArea.Left, workArea.Right - Width);
        var minTop = Clamp(_homeTop - WanderVerticalRange, workArea.Top, workArea.Bottom - Height);
        var maxTop = Clamp(_homeTop + WanderVerticalRange, workArea.Top, workArea.Bottom - Height);

        var nextLeft = RandomInRange(minLeft, maxLeft);
        var nextTop = RandomInRange(minTop, maxTop);

        AnimatePosition(nextLeft, nextTop, WanderAnimationDurationMs);
    }

    private void OnToggleChatClick(object sender, RoutedEventArgs e)
    {
        ShowChatWindow();
    }

    private void OnOpenShopClick(object sender, RoutedEventArgs e)
    {
        ShowWardrobeStoreWindow();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is App app)
        {
            app.OpenSettingsWindow();
        }
    }

    private async void OnFeedClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        await ViewModel.ExecuteFeedAsync();
    }

    private async void OnPettingClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        await ViewModel.ExecutePettingAsync();
    }

    private async void OnWorkClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        await ViewModel.ExecuteWorkAsync();
    }

    private async void OnSystemStatusClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        await ViewModel.ExecuteShowSystemStatusAsync();
    }

    private async void OnTopProcessesClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        await ViewModel.ExecuteShowTopProcessesAsync();
    }

    private async void OnSecurityScanClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        await ViewModel.ExecuteSecurityScanAsync();
    }

    private void OnCycleSkinClick(object sender, RoutedEventArgs e)
    {
        ViewModel?.CycleAppearanceTheme();
    }

    private void OnToggleHatClick(object sender, RoutedEventArgs e)
    {
        ViewModel?.ToggleHat();
    }

    private void OnCycleHatStyleClick(object sender, RoutedEventArgs e)
    {
        ViewModel?.CycleHatStyle();
    }

    private void OnToggleScarfClick(object sender, RoutedEventArgs e)
    {
        ViewModel?.ToggleScarf();
    }

    private void OnCycleScarfStyleClick(object sender, RoutedEventArgs e)
    {
        ViewModel?.CycleScarfStyle();
    }

    private void OnPetInteractionMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _petActionHideTimer.Stop();
        ViewModel?.ShowPetActionPanel();
    }

    private void OnPetInteractionMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        SchedulePetActionPanelHide();
    }

    private void OnPetActionPanelMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _petActionHideTimer.Stop();
        ViewModel?.ShowPetActionPanel();
    }

    private void OnPetActionPanelMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        SchedulePetActionPanelHide();
    }

    private void ShowChatWindow()
    {
        if (ViewModel is null)
        {
            return;
        }

        _chatWindow ??= new ChatWindow(ViewModel)
        {
            Owner = this,
        };

        _chatWindow.ShowNear(this);
    }

    private void ShowWardrobeStoreWindow()
    {
        if (ViewModel is null)
        {
            return;
        }

        _wardrobeStoreWindow ??= new WardrobeStoreWindow(ViewModel)
        {
            Owner = this,
        };

        _wardrobeStoreWindow.ShowNear(this);
    }

    private void SchedulePetActionPanelHide()
    {
        _petActionHideTimer.Stop();
        _petActionHideTimer.Start();
    }

    private void OnPetActionHideTick(object? sender, EventArgs e)
    {
        _petActionHideTimer.Stop();
        if (PetInteractionZone.IsMouseOver || PetActionPanel.IsMouseOver)
        {
            return;
        }

        ViewModel?.HidePetActionPanel();
    }

    private void BindViewModelEvents(MainWindowViewModel? viewModel)
    {
        if (ReferenceEquals(_boundViewModel, viewModel))
        {
            return;
        }

        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _boundViewModel.PetActionVisualRequested -= OnPetActionVisualRequested;
        }

        _boundViewModel = viewModel;
        if (_boundViewModel is null)
        {
            StopWorkAnimation();
            return;
        }

        _boundViewModel.PropertyChanged += OnViewModelPropertyChanged;
        _boundViewModel.PetActionVisualRequested += OnPetActionVisualRequested;
        if (_boundViewModel.IsWorking)
        {
            StartWorkAnimation();
        }
        else
        {
            StopWorkAnimation();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_boundViewModel is null)
        {
            return;
        }

        if (string.Equals(e.PropertyName, nameof(MainWindowViewModel.IsWorking), StringComparison.Ordinal))
        {
            if (_boundViewModel.IsWorking)
            {
                StartWorkAnimation();
            }
            else
            {
                StopWorkAnimation();
            }
        }
    }

    private void OnPetActionVisualRequested(object? sender, PetActionVisualType visualType)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            switch (visualType)
            {
                case PetActionVisualType.Petting:
                    PlayPettingAnimation();
                    break;
                case PetActionVisualType.Feed:
                    PlayFeedAnimation();
                    break;
                case PetActionVisualType.WorkStarted:
                    StartWorkAnimation();
                    break;
                case PetActionVisualType.WorkCompleted:
                    PlayWorkCompletedAnimation();
                    break;
            }
        });
    }

    private void PlayFeedAnimation()
    {
        var scaleX = new DoubleAnimationUsingKeyFrames();
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.09, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(230))));
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));

        var scaleY = new DoubleAnimationUsingKeyFrames();
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(0.94, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(230))));
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));

        PetScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX, HandoffBehavior.SnapshotAndReplace);
        PetScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY, HandoffBehavior.SnapshotAndReplace);
        ShowTransientBadge("喂食中");
    }

    private void PlayPettingAnimation()
    {
        var scaleX = new DoubleAnimationUsingKeyFrames();
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.05, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))));
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(0.98, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220))));
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));

        var scaleY = new DoubleAnimationUsingKeyFrames();
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(1.03, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))));
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(0.97, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220))));
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));

        PetScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX, HandoffBehavior.SnapshotAndReplace);
        PetScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY, HandoffBehavior.SnapshotAndReplace);
        ShowTransientBadge("摸摸~");
    }

    private void StartWorkAnimation()
    {
        if (_isWorkAnimationRunning)
        {
            return;
        }

        _isWorkAnimationRunning = true;
        var rotate = new DoubleAnimation
        {
            From = -3.2,
            To = 3.2,
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            Duration = new Duration(TimeSpan.FromMilliseconds(360)),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };

        PetRotateTransform.BeginAnimation(RotateTransform.AngleProperty, rotate, HandoffBehavior.SnapshotAndReplace);
        ShowPersistentBadge("打工中");
    }

    private void StopWorkAnimation()
    {
        _isWorkAnimationRunning = false;
        PetRotateTransform.BeginAnimation(RotateTransform.AngleProperty, null);
        PetRotateTransform.Angle = 0;
        if (PetActionBadge.Visibility == Visibility.Visible && string.Equals(PetActionBadgeText.Text, "打工中", StringComparison.Ordinal))
        {
            HideBadge();
        }
    }

    private void PlayWorkCompletedAnimation()
    {
        StopWorkAnimation();
        var jump = new DoubleAnimationUsingKeyFrames();
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100))));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220))));
        PetScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, jump, HandoffBehavior.SnapshotAndReplace);
        PetScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, jump, HandoffBehavior.SnapshotAndReplace);
        ShowTransientBadge("收工啦");
    }

    private void ShowPersistentBadge(string text)
    {
        PetActionBadgeText.Text = text;
        PetActionBadge.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#CC1E3A8A"));
        PetActionBadge.Visibility = Visibility.Visible;
        var fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140));
        PetActionBadge.BeginAnimation(OpacityProperty, fadeIn, HandoffBehavior.SnapshotAndReplace);
    }

    private void ShowTransientBadge(string text)
    {
        PetActionBadgeText.Text = text;
        PetActionBadge.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#CC0EA5A6"));
        PetActionBadge.Visibility = Visibility.Visible;
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(680))));
        fade.Completed += (_, _) =>
        {
            if (_isWorkAnimationRunning && string.Equals(PetActionBadgeText.Text, "打工中", StringComparison.Ordinal))
            {
                return;
            }

            HideBadge();
        };
        PetActionBadge.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
    }

    private void HideBadge()
    {
        PetActionBadge.BeginAnimation(OpacityProperty, null);
        PetActionBadge.Opacity = 0;
        PetActionBadge.Visibility = Visibility.Collapsed;
    }

    private void AnimatePosition(double targetLeft, double targetTop, int durationMs)
    {
        var duration = TimeSpan.FromMilliseconds(durationMs);

        var leftAnimation = new DoubleAnimation
        {
            To = targetLeft,
            Duration = new Duration(duration),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
        };

        var topAnimation = new DoubleAnimation
        {
            To = targetTop,
            Duration = new Duration(duration),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
        };

        BeginAnimation(LeftProperty, leftAnimation, HandoffBehavior.SnapshotAndReplace);
        BeginAnimation(TopProperty, topAnimation, HandoffBehavior.SnapshotAndReplace);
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

    private void CaptureHomePosition()
    {
        _homeLeft = Left;
        _homeTop = Top;
        _hasHomePosition = true;
    }

    private double RandomInRange(double min, double max)
    {
        if (max <= min)
        {
            return min;
        }

        return min + _random.NextDouble() * (max - min);
    }

    private void EnsureHomePositionInWorkArea(Rect workArea)
    {
        if (!_hasHomePosition)
        {
            CaptureHomePosition();
        }

        _homeLeft = Clamp(_homeLeft, workArea.Left, workArea.Right - Width);
        _homeTop = Clamp(_homeTop, workArea.Top, workArea.Bottom - Height);
    }

    private bool ShouldPauseWander()
    {
        // Keep quiet when user is working/gaming. Only wander when pet is focused or desktop is foreground.
        if (IsForegroundFullscreenWindow())
        {
            return true;
        }

        if (IsMainWindowForeground())
        {
            return false;
        }

        return !IsDesktopForegroundWindow();
    }

    private bool IsMainWindowForeground()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        var thisHandle = new WindowInteropHelper(this).Handle;
        return foreground == thisHandle;
    }

    private void ParkToHomePosition(Rect workArea)
    {
        EnsureHomePositionInWorkArea(workArea);

        var parkedLeft = _homeLeft;
        var parkedTop = _homeTop;

        if (Math.Abs(Left - parkedLeft) <= ParkingSnapTolerance && Math.Abs(Top - parkedTop) <= ParkingSnapTolerance)
        {
            return;
        }

        AnimatePosition(parkedLeft, parkedTop, ParkingAnimationDurationMs);
    }

    private bool IsForegroundFullscreenWindow()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        var thisHandle = new WindowInteropHelper(this).Handle;
        if (foreground == thisHandle)
        {
            return false;
        }

        if (!NativeMethods.GetWindowRect(foreground, out var rect))
        {
            return false;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            return false;
        }

        var bounds = FormsScreen.FromHandle(foreground).Bounds;
        const int tolerance = 2;
        return Math.Abs(rect.Left - bounds.Left) <= tolerance
            && Math.Abs(rect.Top - bounds.Top) <= tolerance
            && Math.Abs(rect.Right - bounds.Right) <= tolerance
            && Math.Abs(rect.Bottom - bounds.Bottom) <= tolerance;
    }

    private bool IsDesktopForegroundWindow()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        var shellWindow = NativeMethods.GetShellWindow();
        if (foreground == shellWindow)
        {
            return true;
        }

        var classNameBuilder = new StringBuilder(64);
        _ = NativeMethods.GetClassName(foreground, classNameBuilder, classNameBuilder.Capacity);
        var className = classNameBuilder.ToString();
        return string.Equals(className, "Progman", StringComparison.Ordinal)
            || string.Equals(className, "WorkerW", StringComparison.Ordinal);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        internal static extern IntPtr GetShellWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativeRect
    {
        public int Left { get; init; }
        public int Top { get; init; }
        public int Right { get; init; }
        public int Bottom { get; init; }
    }
}




