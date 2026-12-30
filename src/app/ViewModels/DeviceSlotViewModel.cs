using Avalonia.Media;
using Bzb.App.Mvvm;
using Bzb.App.Tray;
using Bzb.Domain.Models;

namespace Bzb.App.ViewModels;

public sealed record DeviceChoiceItem(
    string Id,
    string? Name,
    ConnectionType? ConnectionType)
{
    public string DisplayText
    {
        get
        {
            string baseName = Name ?? Id;
            return ConnectionType switch
            {
                Domain.Models.ConnectionType.BluetoothLe => $"{baseName} (Bluetooth)",
                Domain.Models.ConnectionType.UsbDongle => $"{baseName} (Dongle)",
                _ => baseName
            };
        }
    }

    public override string ToString() => DisplayText;
}

public sealed class ColorOptionViewModel : ObservableObject
{
    private bool _isSelected;

    public DeviceColorPreset Preset { get; }
    public IBrush Brush { get; }
    public RelayCommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(SelectionRingBrush));
            }
        }
    }

    public IBrush SelectionRingBrush => _isSelected ? Brushes.White : Brushes.Transparent;

    public ColorOptionViewModel(DeviceColorPreset preset, Action<DeviceColorPreset> onSelected)
    {
        Preset = preset;
        Brush = new SolidColorBrush(DeviceColorPalette.ToAvaloniaColor(preset));
        SelectCommand = new RelayCommand(() => onSelected(preset));
    }
}

public sealed class DeviceSlotViewModel : ObservableObject
{
    private readonly Action<PeripheralSlotType, DeviceChoiceItem?> _onSelectionChanged;

    private DeviceChoiceItem? _selectedDevice;
    private string? _statusText;
    private bool _suppressCallbacks;

    public PeripheralSlotType Slot { get; }
    public string Title { get; }
    public StreamGeometry IconGeometry { get; }
    public RelayCommand UnbindCommand { get; }

    public DeviceChoiceItem? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (SetProperty(ref _selectedDevice, value))
            {
                OnPropertyChanged(nameof(CanUnbind));
                UnbindCommand.NotifyCanExecuteChanged();

                if (!_suppressCallbacks)
                {
                    _onSelectionChanged(Slot, value);
                }
            }
        }
    }

    public bool CanUnbind => _selectedDevice is not null;

    public string? StatusText
    {
        get => _statusText;
        private set
        {
            if (SetProperty(ref _statusText, value))
            {
                OnPropertyChanged(nameof(HasStatusText));
            }
        }
    }

    public bool HasStatusText => _statusText is not null;

    public DeviceSlotViewModel(
        PeripheralSlotType slot,
        Action<PeripheralSlotType, DeviceChoiceItem?> onSelectionChanged,
        Action<PeripheralSlotType> onUnbindRequested)
    {
        Slot = slot;
        Title = DeviceColorPalette.GetSlotLabel(slot);
        IconGeometry = StreamGeometry.Parse(GetSvgPath(slot));
        _onSelectionChanged = onSelectionChanged;
        UnbindCommand = new RelayCommand(() => onUnbindRequested(slot), () => CanUnbind);
    }

    public void ApplyState(DeviceChoiceItem? selectedDevice, string? statusText)
    {
        _suppressCallbacks = true;
        try
        {
            SelectedDevice = selectedDevice;
            StatusText = statusText;
        }
        finally
        {
            _suppressCallbacks = false;
        }
    }

    private static string GetSvgPath(PeripheralSlotType slot) =>
        slot switch
        {
            PeripheralSlotType.Mouse =>
                "M12 2C8.69 2 6 4.69 6 8V16C6 19.31 8.69 22 12 22C15.31 22 18 19.31 18 16V8C18 4.69 15.31 2 12 2ZM13 9H11V5H13V9Z",
            PeripheralSlotType.Keyboard =>
                "M20 5H4C2.9 5 2 5.9 2 7V17C2 18.1 2.9 19 4 19H20C21.1 19 22 18.1 22 17V7C22 5.9 21.1 5 20 5ZM11 8H13V10H11V8ZM11 11H13V13H11V11ZM8 8H10V10H8V8ZM8 11H10V13H8V11ZM7 13H5V11H7V13ZM7 10H5V8H7V10ZM16 17H8V15H16V17ZM16 13H14V11H16V13ZM16 10H14V8H16V10ZM19 13H17V11H19V13ZM19 10H17V8H19V10Z",
            PeripheralSlotType.Headset =>
                "M12 3C7.03 3 3 7.03 3 12V19C3 20.1 3.9 21 5 21H8V13H5V12C5 8.13 8.13 5 12 5C15.87 5 19 8.13 19 12V13H16V21H19C20.1 21 21 20.1 21 19V12C21 7.03 16.97 3 12 3Z",
            _ => string.Empty
        };
}
