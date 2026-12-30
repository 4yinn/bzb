using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using Bzb.App.Mvvm;
using Bzb.App.Tray;
using Bzb.Application.Bindings;
using Bzb.Application.Configuration;
using Bzb.Application.Monitoring;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;

namespace Bzb.App.ViewModels;

public sealed class ConfigurationViewModel : ObservableObject
{
    private readonly IBatteryMonitorService _monitorService;
    private readonly IConfigurationStore _configurationStore;
    private readonly IAutoStartService _autoStartService;
    private readonly IErrorLogWriter _errorLogWriter;
    private readonly Action<AppConfiguration> _onConfigurationSaved;
    private readonly Action _onRequestHide;

    private AppConfiguration _configuration;
    private BatteryScanResult? _latestScan;
    private bool _startWithSystem;
    private decimal? _lowBatteryPercent;
    private decimal? _criticalBatteryPercent;
    private DeviceColorPreset _accentColor;
    private IBrush _accentBrush;
    private IBrush _subtleBorderBrush;
    private string? _feedbackMessage;
    private bool _isRebuildingDevices;

    public ObservableCollection<DeviceChoiceItem> AvailableDevices { get; } = [];
    public ObservableCollection<DeviceSlotViewModel> Slots { get; } = [];
    public ObservableCollection<ColorOptionViewModel> ColorOptions { get; }

    public AsyncRelayCommand RefreshCommand { get; }
    public RelayCommand UnbindAllCommand { get; }
    public AsyncRelayCommand CompleteCommand { get; }

    public bool StartWithSystem
    {
        get => _startWithSystem;
        set => SetProperty(ref _startWithSystem, value);
    }

    public decimal? LowBatteryPercent
    {
        get => _lowBatteryPercent;
        set => SetProperty(ref _lowBatteryPercent, value);
    }

    public decimal? CriticalBatteryPercent
    {
        get => _criticalBatteryPercent;
        set => SetProperty(ref _criticalBatteryPercent, value);
    }

    public IBrush AccentBrush
    {
        get => _accentBrush;
        private set => SetProperty(ref _accentBrush, value);
    }

    public IBrush SubtleBorderBrush
    {
        get => _subtleBorderBrush;
        private set => SetProperty(ref _subtleBorderBrush, value);
    }

    public string? FeedbackMessage
    {
        get => _feedbackMessage;
        private set
        {
            if (SetProperty(ref _feedbackMessage, value))
            {
                OnPropertyChanged(nameof(HasFeedbackMessage));
            }
        }
    }

    public bool HasFeedbackMessage => _feedbackMessage is not null;

    public bool HasAnyBinding => _configuration.DeviceBindings.Any(static b => b.PeripheralId is not null);

    public ConfigurationViewModel(
        AppConfiguration initialConfiguration,
        IBatteryMonitorService monitorService,
        IConfigurationStore configurationStore,
        IAutoStartService autoStartService,
        IErrorLogWriter errorLogWriter,
        Action<AppConfiguration> onConfigurationSaved,
        Action onRequestHide)
    {
        _configuration = initialConfiguration ?? throw new ArgumentNullException(nameof(initialConfiguration));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _configurationStore = configurationStore ?? throw new ArgumentNullException(nameof(configurationStore));
        _autoStartService = autoStartService ?? throw new ArgumentNullException(nameof(autoStartService));
        _errorLogWriter = errorLogWriter ?? throw new ArgumentNullException(nameof(errorLogWriter));
        _onConfigurationSaved = onConfigurationSaved ?? throw new ArgumentNullException(nameof(onConfigurationSaved));
        _onRequestHide = onRequestHide ?? throw new ArgumentNullException(nameof(onRequestHide));

        _startWithSystem = initialConfiguration.Startup.StartWithSystem;
        _lowBatteryPercent = initialConfiguration.BatteryThresholds.LowBatteryPercent;
        _criticalBatteryPercent = initialConfiguration.BatteryThresholds.CriticalBatteryPercent;
        _accentColor = initialConfiguration.Appearance.AccentColor;

        Color accent = DeviceColorPalette.ToAvaloniaColor(_accentColor);
        _accentBrush = new SolidColorBrush(accent);
        _subtleBorderBrush = new SolidColorBrush(Color.FromArgb(110, accent.R, accent.G, accent.B));

        ColorOptions = new ObservableCollection<ColorOptionViewModel>(
            DeviceColorPalette.AllPresets.Select(p => new ColorOptionViewModel(p, SelectAccentColor)));

        UpdateColorSelectionFlags();

        foreach (PeripheralSlotBinding binding in initialConfiguration.DeviceBindings.OrderBy(static b => b.Slot))
        {
            Slots.Add(new DeviceSlotViewModel(
                binding.Slot,
                OnSlotDeviceChanged,
                OnUnbindSlot));
        }

        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        UnbindAllCommand = new RelayCommand(UnbindAll, () => HasAnyBinding);
        CompleteCommand = new AsyncRelayCommand(CompleteAsync);

        SyncSlotsFromState();
    }

    public void ApplyScanResult(BatteryScanResult scanResult)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplyScanOnUiThread(scanResult);
        }
        else
        {
            Dispatcher.UIThread.Post(() => ApplyScanOnUiThread(scanResult));
        }
    }

    private void SelectAccentColor(DeviceColorPreset preset)
    {
        _accentColor = preset;
        Color color = DeviceColorPalette.ToAvaloniaColor(preset);
        AccentBrush = new SolidColorBrush(color);
        SubtleBorderBrush = new SolidColorBrush(Color.FromArgb(110, color.R, color.G, color.B));
        DeviceColorPalette.ApplyGlobalAccentColor(preset);
        UpdateColorSelectionFlags();
    }

    private void UpdateColorSelectionFlags()
    {
        foreach (ColorOptionViewModel option in ColorOptions)
        {
            option.IsSelected = option.Preset == _accentColor;
        }
    }

    private void ApplyScanOnUiThread(BatteryScanResult scanResult)
    {
        _latestScan = scanResult;
        RebuildAvailableDevices();
        SyncSlotsFromState();
    }

    private async Task RefreshAsync()
    {
        FeedbackMessage = null;

        try
        {
            BatteryScanResult result = await _monitorService.CheckAsync(CancellationToken.None).ConfigureAwait(true);
            ApplyScanOnUiThread(result);

            if (result.FromCache)
            {
                int remainingSeconds = Math.Max(1, (int)Math.Ceiling((result.NextAllowedCheckAt - DateTimeOffset.UtcNow).TotalSeconds));
                FeedbackMessage = $"Os dispositivos foram atualizados recentemente. Aguarde {remainingSeconds}s para atualizar novamente.";
            }
        }
        catch (Exception ex)
        {
            FeedbackMessage = "Não foi possível consultar os dispositivos. Verifique o log para mais detalhes.";
            await _errorLogWriter.WriteAsync(
                new ErrorLogEntry(
                    DateTimeOffset.UtcNow,
                    nameof(ConfigurationViewModel),
                    nameof(RefreshAsync),
                    ex.Message,
                    null,
                    ex.GetType().FullName,
                    ex.StackTrace),
                CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnSlotDeviceChanged(PeripheralSlotType slot, DeviceChoiceItem? selected)
    {
        if (_isRebuildingDevices)
        {
            return;
        }

        IReadOnlyList<PeripheralSlotBinding> updated = selected is null
            ? PeripheralBindingManager.UnbindSlot(_configuration.DeviceBindings, slot)
            : PeripheralBindingManager.Bind(_configuration.DeviceBindings, slot, selected.Id, selected.Name);

        _configuration = _configuration with { DeviceBindings = updated };
        SyncSlotsFromState();
    }

    private void OnUnbindSlot(PeripheralSlotType slot)
    {
        IReadOnlyList<PeripheralSlotBinding> updated = PeripheralBindingManager.UnbindSlot(
            _configuration.DeviceBindings,
            slot);

        _configuration = _configuration with { DeviceBindings = updated };
        SyncSlotsFromState();
    }

    private void UnbindAll()
    {
        IReadOnlyList<PeripheralSlotBinding> updated = PeripheralBindingManager.UnbindAll(_configuration.DeviceBindings);
        _configuration = _configuration with { DeviceBindings = updated };
        SyncSlotsFromState();
    }

    private async Task CompleteAsync()
    {
        FeedbackMessage = null;

        if (_lowBatteryPercent is null || _criticalBatteryPercent is null)
        {
            FeedbackMessage = "Informe os percentuais de bateria baixa e crítica.";
            return;
        }

        AppConfiguration updatedConfig = _configuration with
        {
            BatteryThresholds = new BatteryThresholdConfiguration(
                LowBatteryPercent: (int)_lowBatteryPercent.Value,
                CriticalBatteryPercent: (int)_criticalBatteryPercent.Value),
            Startup = new StartupConfiguration(StartWithSystem),
            Appearance = new AppearanceConfiguration(_accentColor)
        };

        ConfigurationValidationResult validation = AppConfigurationValidator.Validate(updatedConfig);
        if (!validation.IsValid)
        {
            FeedbackMessage = validation.Errors[0];
            return;
        }

        try
        {
            await _configurationStore.SaveAsync(updatedConfig, CancellationToken.None).ConfigureAwait(true);
            _configuration = updatedConfig;

            try
            {
                _autoStartService.SetEnabled(updatedConfig.Startup.StartWithSystem);
            }
            catch (Exception autoStartEx)
            {
                await _errorLogWriter.WriteAsync(
                    new ErrorLogEntry(
                        DateTimeOffset.UtcNow,
                        nameof(ConfigurationViewModel),
                        "SetAutoStart",
                        autoStartEx.Message,
                        null,
                        autoStartEx.GetType().FullName,
                        autoStartEx.StackTrace),
                    CancellationToken.None).ConfigureAwait(true);
            }

            _onConfigurationSaved(updatedConfig);
            _onRequestHide();
        }
        catch (Exception ex)
        {
            FeedbackMessage = "Não foi possível salvar as configurações. Verifique o log para mais detalhes.";
            await _errorLogWriter.WriteAsync(
                new ErrorLogEntry(
                    DateTimeOffset.UtcNow,
                    nameof(ConfigurationViewModel),
                    nameof(CompleteAsync),
                    ex.Message,
                    null,
                    ex.GetType().FullName,
                    ex.StackTrace),
                CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void RebuildAvailableDevices()
    {
        Dictionary<string, DeviceChoiceItem> choicesById = new(StringComparer.Ordinal);

        if (_latestScan is not null)
        {
            foreach (BatteryReading reading in _latestScan.Readings)
            {
                string id = reading.Peripheral.Id.Value;
                choicesById[id] = new DeviceChoiceItem(id, reading.Peripheral.Name, reading.Peripheral.ConnectionType);
            }
        }

        foreach (PeripheralSlotBinding binding in _configuration.DeviceBindings)
        {
            if (binding.PeripheralId is not null && !choicesById.ContainsKey(binding.PeripheralId))
            {
                choicesById[binding.PeripheralId] = new DeviceChoiceItem(
                    binding.PeripheralId,
                    binding.LastKnownName,
                    ConnectionType: null);
            }
        }

        _isRebuildingDevices = true;
        try
        {
            AvailableDevices.Clear();
            foreach (DeviceChoiceItem item in choicesById.Values.OrderBy(static d => d.DisplayText, StringComparer.CurrentCultureIgnoreCase))
            {
                AvailableDevices.Add(item);
            }
        }
        finally
        {
            _isRebuildingDevices = false;
        }
    }

    private void SyncSlotsFromState()
    {
        Dictionary<string, BatteryReading> readingsById = new(StringComparer.Ordinal);
        if (_latestScan is not null)
        {
            foreach (BatteryReading reading in _latestScan.Readings)
            {
                readingsById[reading.Peripheral.Id.Value] = reading;
            }
        }

        foreach (DeviceSlotViewModel slotVm in Slots)
        {
            PeripheralSlotBinding binding = _configuration.DeviceBindings.Single(b => b.Slot == slotVm.Slot);

            DeviceChoiceItem? selectedChoice = binding.PeripheralId is null
                ? null
                : AvailableDevices.FirstOrDefault(d => string.Equals(d.Id, binding.PeripheralId, StringComparison.Ordinal));

            string? statusText = null;
            if (binding.PeripheralId is not null)
            {
                if (readingsById.TryGetValue(binding.PeripheralId, out BatteryReading? reading) &&
                    reading.Status == BatteryReadStatus.Available &&
                    reading.Percentage is not null)
                {
                    statusText = reading.Percentage.Value.ToString();
                }
                else
                {
                    statusText = "—";
                }
            }

            slotVm.ApplyState(selectedChoice, statusText);
        }

        OnPropertyChanged(nameof(HasAnyBinding));
        UnbindAllCommand.NotifyCanExecuteChanged();
    }
}
