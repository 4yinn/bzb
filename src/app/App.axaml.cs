using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Bzb.App.Tray;
using Bzb.App.ViewModels;
using Bzb.Application.Bindings;
using Bzb.Application.Configuration;
using Bzb.Application.Monitoring;
using Bzb.Application.Notifications;
using Bzb.Domain.Abstractions;
using Bzb.Infra.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Bzb.App;

public partial class App : Avalonia.Application, IDisposable
{
    private ServiceProvider? _serviceProvider;
    private TrayIconController? _trayController;
    private IBatteryPollingScheduler? _scheduler;
    private IBoundPeripheralProjectionService? _projectionService;
    private IBatteryNotificationCoordinator? _notificationCoordinator;
    private AppConfiguration? _currentConfiguration;
    private BatteryScanResult? _latestScan;

    private MainWindow? _mainWindow;
    private ConfigurationViewModel? _configurationViewModel;
    private TaskbarIndicatorWindow? _taskbarIndicatorWindow;
    private TaskbarIndicatorViewModel? _taskbarIndicatorViewModel;
    private bool _resourcesCleanedUp;
    private bool _isShuttingDown;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _currentConfiguration = BzbServiceCollectionExtensions
                .LoadInitialConfigurationAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            DeviceColorPalette.ApplyGlobalAccentColor(_currentConfiguration.Appearance.AccentColor);

            ServiceCollection services = new();
            services.AddBzbCore(_currentConfiguration);
            _serviceProvider = services.BuildServiceProvider();

            _projectionService = _serviceProvider.GetRequiredService<IBoundPeripheralProjectionService>();
            _notificationCoordinator = _serviceProvider.GetRequiredService<IBatteryNotificationCoordinator>();
            _scheduler = _serviceProvider.GetRequiredService<IBatteryPollingScheduler>();

            _trayController = new TrayIconController(
                application: this,
                onOpenSettings: OpenConfigurationWindow,
                onExit: () => ShutdownApplication(desktop));

            if (OperatingSystem.IsWindows())
            {
                _taskbarIndicatorViewModel = new TaskbarIndicatorViewModel();
                _taskbarIndicatorWindow = new TaskbarIndicatorWindow(
                    onOpenSettings: OpenConfigurationWindow,
                    onExit: () => ShutdownApplication(desktop))
                {
                    DataContext = _taskbarIndicatorViewModel
                };
                _taskbarIndicatorWindow.Closing += (_, e) =>
                {
                    if (e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown)
                    {
                        ShutdownApplication(desktop);
                    }
                };
            }

            _trayController.Update([]);

            _scheduler.ScanCompleted += OnScanCompleted;
            _scheduler.Start(runImmediately: true);

            desktop.ShutdownRequested += (_, _) =>
            {
                _mainWindow?.AllowCloseForShutdown();
                CleanupResources();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnScanCompleted(object? sender, BatteryScanResult scanResult)
    {
        _latestScan = scanResult;
        RefreshTray();
        _configurationViewModel?.ApplyScanResult(scanResult);
    }

    private void RefreshTray()
    {
        if (_trayController is null || _projectionService is null || _currentConfiguration is null)
        {
            return;
        }

        IReadOnlyList<ActiveTrayPeripheral> active = _projectionService.ProjectActiveTrayPeripherals(
            _currentConfiguration.DeviceBindings,
            _latestScan,
            _currentConfiguration.BatteryThresholds);

        if (OperatingSystem.IsWindows())
        {
            _trayController.UpdateSummaryIcon(active);
            UpdateTaskbarIndicator(active);
        }
        else
        {
            _trayController.Update(active);
        }

        if (_notificationCoordinator is not null)
        {
            _ = _notificationCoordinator.ProcessAsync(active, CancellationToken.None);
        }
    }

    private void UpdateTaskbarIndicator(IReadOnlyList<ActiveTrayPeripheral> active)
    {
        if (_taskbarIndicatorViewModel is null || _taskbarIndicatorWindow is null)
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplyTaskbarIndicatorUpdate(active);
        }
        else
        {
            Dispatcher.UIThread.Post(() => ApplyTaskbarIndicatorUpdate(active));
        }
    }

    private void ApplyTaskbarIndicatorUpdate(IReadOnlyList<ActiveTrayPeripheral> active)
    {
        if (_taskbarIndicatorViewModel is null || _taskbarIndicatorWindow is null)
        {
            return;
        }

        _taskbarIndicatorViewModel.Update(active);

        if (_taskbarIndicatorViewModel.HasDevices)
        {
            if (!_taskbarIndicatorWindow.IsVisible)
            {
                _taskbarIndicatorWindow.Show();
            }

            _taskbarIndicatorWindow.ApplyNativeAnchor();
        }
        else if (_taskbarIndicatorWindow.IsVisible)
        {
            _taskbarIndicatorWindow.Hide();
        }
    }

    private void OpenConfigurationWindow()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(OpenConfigurationWindow);
            return;
        }

        if (_serviceProvider is null || _currentConfiguration is null)
        {
            return;
        }

        if (_mainWindow is null)
        {
            _configurationViewModel = new ConfigurationViewModel(
                initialConfiguration: _currentConfiguration,
                monitorService: _serviceProvider.GetRequiredService<IBatteryMonitorService>(),
                configurationStore: _serviceProvider.GetRequiredService<IConfigurationStore>(),
                autoStartService: _serviceProvider.GetRequiredService<IAutoStartService>(),
                errorLogWriter: _serviceProvider.GetRequiredService<IErrorLogWriter>(),
                onConfigurationSaved: OnConfigurationSaved,
                onRequestHide: () =>
                {
                    _mainWindow?.Hide();
                    _taskbarIndicatorWindow?.ApplyNativeAnchor();
                });

            if (_latestScan is not null)
            {
                _configurationViewModel.ApplyScanResult(_latestScan);
            }

            _mainWindow = new MainWindow
            {
                Icon = _trayController?.AppWindowIcon,
                DataContext = _configurationViewModel,
                OnHiddenToTray = () => Dispatcher.UIThread.Post(
                    () => _taskbarIndicatorWindow?.ApplyNativeAnchor(),
                    DispatcherPriority.Background)
            };
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
        _taskbarIndicatorWindow?.ApplyNativeAnchor();
    }

    private void OnConfigurationSaved(AppConfiguration updatedConfiguration)
    {
        _currentConfiguration = updatedConfiguration;
        _notificationCoordinator?.Reset();
        RefreshTray();
    }

    private void ShutdownApplication(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShutdownApplication(desktop));
            return;
        }

        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;

        _mainWindow?.AllowCloseForShutdown();
        _mainWindow?.Close();
        _taskbarIndicatorWindow?.Close();
        CleanupResources();
        desktop.Shutdown();
    }

    private void CleanupResources()
    {
        if (_resourcesCleanedUp)
        {
            return;
        }

        _resourcesCleanedUp = true;
        _trayController?.Dispose();
        _trayController = null;

        bool schedulerStoppedCleanly = true;

        if (_scheduler is not null)
        {
            IBatteryPollingScheduler scheduler = _scheduler;
            _scheduler = null;
            scheduler.ScanCompleted -= OnScanCompleted;

            Task disposeTask = scheduler.DisposeAsync().AsTask();
            schedulerStoppedCleanly = disposeTask.Wait(TimeSpan.FromMilliseconds(250));
        }

        if (schedulerStoppedCleanly)
        {
            _serviceProvider?.Dispose();
        }

        _serviceProvider = null;
    }

    public void Dispose()
    {
        CleanupResources();
        GC.SuppressFinalize(this);
    }
}
