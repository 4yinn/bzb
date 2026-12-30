using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Bzb.Application.Bindings;

namespace Bzb.App.Tray;

internal sealed class TrayIconController : IDisposable
{
    private readonly Avalonia.Application _application;
    private readonly TrayIconRenderer _renderer = new();
    private readonly Action _onOpenSettings;
    private readonly Action _onExit;
    private readonly TrayIcons _trayIcons = [];

    private bool _disposed;

    public WindowIcon AppWindowIcon => _renderer.GetStandbyIcon();

    public TrayIconController(
        Avalonia.Application application,
        Action onOpenSettings,
        Action onExit)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _onOpenSettings = onOpenSettings ?? throw new ArgumentNullException(nameof(onOpenSettings));
        _onExit = onExit ?? throw new ArgumentNullException(nameof(onExit));

        TrayIcon.SetIcons(_application, _trayIcons);
    }

    public void Update(IReadOnlyList<ActiveTrayPeripheral> activePeripherals)
    {
        if (_disposed)
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplyUpdate(activePeripherals);
        }
        else
        {
            Dispatcher.UIThread.Post(() => ApplyUpdate(activePeripherals));
        }
    }

    public void UpdateSummaryIcon(IReadOnlyList<ActiveTrayPeripheral> activePeripherals)
    {
        if (_disposed)
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplySummaryIcon(activePeripherals);
        }
        else
        {
            Dispatcher.UIThread.Post(() => ApplySummaryIcon(activePeripherals));
        }
    }

    private void ApplySummaryIcon(IReadOnlyList<ActiveTrayPeripheral> activePeripherals)
    {
        if (_disposed)
        {
            return;
        }

        ClearExistingIcons();
        _trayIcons.Add(CreateTrayIcon(_renderer.GetStandbyIcon(), "Bzb"));
    }

    private void ApplyUpdate(IReadOnlyList<ActiveTrayPeripheral> activePeripherals)
    {
        if (_disposed)
        {
            return;
        }

        ClearExistingIcons();

        if (activePeripherals.Count == 0)
        {
            TrayIcon standby = CreateTrayIcon(
                icon: _renderer.GetStandbyIcon(),
                toolTip: "Bzb");

            _trayIcons.Add(standby);
            return;
        }

        foreach (ActiveTrayPeripheral item in activePeripherals)
        {
            string slotLabel = DeviceColorPalette.GetSlotLabel(item.Slot);
            string toolTip = item.DisplayName is not null
                ? $"{slotLabel} • {item.DisplayName} — {item.Percentage}"
                : $"{slotLabel} — {item.Percentage}";

            WindowIcon icon = _renderer.GetDeviceIcon(item.Slot, item.Percentage);
            _trayIcons.Add(CreateTrayIcon(icon, toolTip));
        }
    }

    private TrayIcon CreateTrayIcon(WindowIcon icon, string toolTip)
    {
        NativeMenu menu = new();

        NativeMenuItem openItem = new("Abrir configuração");
        openItem.Click += (_, _) => _onOpenSettings();

        NativeMenuItem exitItem = new("Sair");
        exitItem.Click += (_, _) => _onExit();

        menu.Items.Add(openItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        TrayIcon trayIcon = new()
        {
            Icon = icon,
            ToolTipText = toolTip,
            Menu = menu,
            IsVisible = true
        };

        trayIcon.Clicked += (_, _) => _onOpenSettings();
        return trayIcon;
    }

    private void ClearExistingIcons()
    {
        foreach (TrayIcon icon in _trayIcons)
        {
            icon.IsVisible = false;
            icon.Dispose();
        }

        _trayIcons.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (Dispatcher.UIThread.CheckAccess())
        {
            ClearExistingIcons();
        }
        else
        {
            Dispatcher.UIThread.Post(ClearExistingIcons);
        }
    }
}
