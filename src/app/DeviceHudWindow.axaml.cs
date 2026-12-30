using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Bzb.App.ViewModels;

namespace Bzb.App;

public partial class DeviceHudWindow : Window
{
    private readonly Action _onOpenSettings;

    public DeviceHudWindow()
        : this(static () => { })
    {
    }

    public DeviceHudWindow(Action onOpenSettings)
    {
        _onOpenSettings = onOpenSettings ?? throw new ArgumentNullException(nameof(onOpenSettings));
        InitializeComponent();

        Deactivated += (_, _) => Hide();
    }

    public void ShowForDevice(TaskbarDeviceItem device, PixelPoint anchorTopRight, double scale)
    {
        DataContext = device;

        int hudWidthPx = (int)(220 * scale);
        int hudHeightPx = (int)(115 * scale);
        int marginPx = (int)(8 * scale);

        int x = Math.Max(0, anchorTopRight.X - hudWidthPx);
        int y = Math.Max(0, anchorTopRight.Y - hudHeightPx - marginPx);

        Position = new PixelPoint(x, y);

        if (!IsVisible)
        {
            Show();
        }

        Activate();
    }

    private void OnOpenSettingsClick(object? sender, RoutedEventArgs e)
    {
        Hide();
        _onOpenSettings();
    }
}
