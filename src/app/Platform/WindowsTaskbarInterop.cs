using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Bzb.App.Platform;

[SupportedOSPlatform("windows")]
internal static class WindowsTaskbarInterop
{
    private const int GwlExStyle = -20;
    private const nint WsExTopMost = 0x00000008;
    private const nint WsExToolWindow = 0x00000080;
    private const nint WsExNoActivate = 0x08000000;

    private static readonly HashSet<string> ShellFlyoutClassNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows.UI.Core.CoreWindow",
        "ControlCenterWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "NotifyIconOverflowWindow",
        "Shell_InputSwitchTopLevelWindow",
        "Xaml_WindowedPopupClass",
        "TaskListThumbnailWnd",
        "#32768"
    };

    private static readonly IntPtr HwndTopMost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    private const uint EventSystemForeground = 0x0003;
    private const uint WineventOutOfContext = 0x0000;

    internal delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    public static bool TryGetTrayNotifyRect(out Rect trayRect)
    {
        trayRect = default;

        IntPtr shellTray = FindWindowW("Shell_TrayWnd", null);
        if (shellTray == IntPtr.Zero)
        {
            return false;
        }

        IntPtr trayNotify = FindWindowExW(shellTray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (trayNotify == IntPtr.Zero)
        {
            return false;
        }

        return GetWindowRect(trayNotify, out trayRect) && trayRect.Height > 0;
    }

    public static void ApplyTaskbarOverlayStyles(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        nint currentStyle = GetWindowLongPtrW(hwnd, GwlExStyle);
        nint updatedStyle = currentStyle | WsExToolWindow | WsExNoActivate;
        if (updatedStyle != currentStyle)
        {
            _ = SetWindowLongPtrW(hwnd, GwlExStyle, updatedStyle);
        }

        _ = SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    public static void EnsureTopMost(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        _ = SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    public static bool IsForegroundFullscreen(int screenWidth, int screenHeight)
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        IntPtr shellTray = FindWindowW("Shell_TrayWnd", null);
        IntPtr desktop = GetDesktopWindow();
        IntPtr shell = GetShellWindow();
        if (foreground == shellTray || foreground == desktop || foreground == shell)
        {
            return false;
        }

        if (!GetWindowRect(foreground, out Rect rect))
        {
            return false;
        }

        return rect.Left <= 0 && rect.Top <= 0 && rect.Width >= screenWidth && rect.Height >= screenHeight;
    }

    public static bool IsForegroundShellFlyoutOrTopMost(IntPtr ownWindowHandle, IntPtr ownHudHandle)
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero || foreground == ownWindowHandle || foreground == ownHudHandle)
        {
            return false;
        }

        IntPtr shellTray = FindWindowW("Shell_TrayWnd", null);
        IntPtr desktop = GetDesktopWindow();
        IntPtr shell = GetShellWindow();
        if (foreground == shellTray || foreground == desktop || foreground == shell)
        {
            return false;
        }

        nint exStyle = GetWindowLongPtrW(foreground, GwlExStyle);
        if ((exStyle & WsExTopMost) != 0)
        {
            return true;
        }

        string? className = TryGetWindowClassName(foreground);
        return className is not null && ShellFlyoutClassNames.Contains(className);
    }

    private static string? TryGetWindowClassName(IntPtr hwnd)
    {
        char[] buffer = new char[256];
        int length = GetClassNameW(hwnd, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : null;
    }

    public static IntPtr HookForegroundChanged(WinEventDelegate callback) =>
        SetWinEventHook(
            EventSystemForeground,
            EventSystemForeground,
            IntPtr.Zero,
            callback,
            0,
            0,
            WineventOutOfContext);

    public static void Unhook(IntPtr hook)
    {
        if (hook != IntPtr.Zero)
        {
            _ = UnhookWinEvent(hook);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindowW(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindowExW(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtrW(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtrW(IntPtr hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassNameW(IntPtr hWnd, [Out] char[] lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);
}
