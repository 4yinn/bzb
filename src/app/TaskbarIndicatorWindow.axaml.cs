using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using Bzb.App.Platform;
using Bzb.App.ViewModels;

namespace Bzb.App;

public partial class TaskbarIndicatorWindow : Window
{
    private readonly Action _onOpenSettings;
    private readonly Action _onExit;
    private readonly DeviceHudWindow _hudWindow;
    private WindowsTaskbarInterop.WinEventDelegate? _foregroundDelegate;
    private IntPtr _foregroundHook;
    private bool _stylesApplied;

    public TaskbarIndicatorWindow()
        : this(static () => { }, static () => { })
    {
    }

    public TaskbarIndicatorWindow(Action onOpenSettings, Action onExit)
    {
        _onOpenSettings = onOpenSettings ?? throw new ArgumentNullException(nameof(onOpenSettings));
        _onExit = onExit ?? throw new ArgumentNullException(nameof(onExit));
        _hudWindow = new DeviceHudWindow(_onOpenSettings);

        InitializeComponent();

        Opened += OnWindowOpened;
        Closed += OnWindowClosed;
        SizeChanged += (_, _) => ApplyNativeAnchor();
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        if (OperatingSystem.IsWindows() && _foregroundHook == IntPtr.Zero)
        {
            _foregroundDelegate = OnForegroundWindowChanged;
            _foregroundHook = WindowsTaskbarInterop.HookForegroundChanged(_foregroundDelegate);
        }

        ApplyNativeAnchor();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _hudWindow.Close();

        if (OperatingSystem.IsWindows() && _foregroundHook != IntPtr.Zero)
        {
            WindowsTaskbarInterop.Unhook(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
            _foregroundDelegate = null;
        }
    }

    private void OnForegroundWindowChanged(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (!IsVisible)
        {
            return;
        }

        Dispatcher.UIThread.Post(ReassertTopMostOnly, DispatcherPriority.Background);
    }

    private void ReassertTopMostOnly()
    {
        if (!OperatingSystem.IsWindows() || !IsVisible)
        {
            return;
        }

        if (ShouldYieldZOrderToForeground())
        {
            return;
        }

        IPlatformHandle? handle = TryGetPlatformHandle();
        if (handle is not null)
        {
            WindowsTaskbarInterop.EnsureTopMost(handle.Handle);
        }
    }

    private bool ShouldYieldZOrderToForeground()
    {
        Screen? primary = Screens.Primary;
        if (primary is not null &&
            WindowsTaskbarInterop.IsForegroundFullscreen(primary.Bounds.Width, primary.Bounds.Height))
        {
            return true;
        }

        IntPtr ownHandle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        IntPtr hudHandle = _hudWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        return WindowsTaskbarInterop.IsForegroundShellFlyoutOrTopMost(ownHandle, hudHandle);
    }

    public void ApplyNativeAnchor()
    {
        if (!OperatingSystem.IsWindows() || !IsVisible)
        {
            return;
        }

        IPlatformHandle? handle = TryGetPlatformHandle();
        if (handle is not null)
        {
            if (!_stylesApplied)
            {
                WindowsTaskbarInterop.ApplyTaskbarOverlayStyles(handle.Handle);
                _stylesApplied = true;
            }
            else if (!ShouldYieldZOrderToForeground())
            {
                WindowsTaskbarInterop.EnsureTopMost(handle.Handle);
            }
        }

        if (!WindowsTaskbarInterop.TryGetTrayNotifyRect(out WindowsTaskbarInterop.Rect trayRect))
        {
            return;
        }

        double scale = Screens.Primary?.Scaling ?? 1.0;

        if (DataContext is TaskbarIndicatorViewModel vm)
        {
            double logicalTaskbarHeight = Math.Max(32, trayRect.Height / scale);
            if (Math.Abs(vm.StripHeight - logicalTaskbarHeight) > 0.5)
            {
                vm.StripHeight = logicalTaskbarHeight;
            }
        }

        int widthPx = Math.Max((int)Math.Ceiling(Bounds.Width * scale), (int)(70 * scale));
        int heightPx = Math.Max((int)Math.Ceiling(Bounds.Height * scale), (int)(26 * scale));
        int gapPx = (int)(4 * scale);

        PixelPoint target = new(
            Math.Max(0, trayRect.Left - widthPx - gapPx),
            trayRect.Top + (trayRect.Height - heightPx) / 2);

        if (Position != target)
        {
            Position = target;
        }
    }

    private void OnIndicatorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TaskbarDeviceItem item })
        {
            return;
        }

        if (_hudWindow.IsVisible && ReferenceEquals(_hudWindow.DataContext, item))
        {
            _hudWindow.Hide();
            return;
        }

        double scale = Screens.Primary?.Scaling ?? 1.0;
        PixelPoint anchorTopRight = new(Position.X + (int)(Bounds.Width * scale), Position.Y);
        _hudWindow.ShowForDevice(item, anchorTopRight, scale);
    }

    private void OnOpenSettingsClick(object? sender, RoutedEventArgs e)
    {
        _hudWindow.Hide();
        _onOpenSettings();
    }

    private void OnExitClick(object? sender, RoutedEventArgs e) => _onExit();
}
