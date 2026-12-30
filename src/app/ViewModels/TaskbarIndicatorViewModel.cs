using System.Collections.ObjectModel;
using Avalonia.Media;
using Bzb.App.Mvvm;
using Bzb.App.Tray;
using Bzb.Application.Bindings;
using Bzb.Domain.Models;

namespace Bzb.App.ViewModels;

public sealed record TaskbarDeviceItem(
    PeripheralSlotType Slot,
    string SlotTitle,
    string DeviceName,
    StreamGeometry IconGeometry,
    int PercentageValue,
    string PercentageText,
    bool IsCharging,
    string StatusDescription,
    string ToolTipText);

public sealed class TaskbarIndicatorViewModel : ObservableObject
{
    private TaskbarDeviceItem? _selectedHudDevice;
    private double _stripHeight = 48;

    public ObservableCollection<TaskbarDeviceItem> Devices { get; } = [];
    public StreamGeometry ChargingIconGeometry { get; } = StreamGeometry.Parse("M11 21H10L11 14H7.5C6.9 14 6.6 13.3 7 12.8L13 3H14L13 10H16.5C17.1 10 17.4 10.7 17 11.2L11 21Z");

    public bool HasDevices => Devices.Count > 0;

    public double StripHeight
    {
        get => _stripHeight;
        set => SetProperty(ref _stripHeight, value);
    }

    public TaskbarDeviceItem? SelectedHudDevice
    {
        get => _selectedHudDevice;
        private set
        {
            if (SetProperty(ref _selectedHudDevice, value))
            {
                OnPropertyChanged(nameof(IsHudOpen));
            }
        }
    }

    public bool IsHudOpen => _selectedHudDevice is not null;

    public void Update(IReadOnlyList<ActiveTrayPeripheral> activePeripherals)
    {
        PeripheralSlotType? openSlot = _selectedHudDevice?.Slot;
        Devices.Clear();

        foreach (ActiveTrayPeripheral item in activePeripherals)
        {
            string slotTitle = DeviceColorPalette.GetSlotLabel(item.Slot);
            string deviceName = item.DisplayName ?? slotTitle;
            string percentText = item.Percentage.ToString();
            bool isCharging = item.IsCharging == true;
            string statusDesc = isCharging ? "Carregando" : "Conectado";
            string toolTip = isCharging
                ? $"{slotTitle} • {deviceName} — {percentText} (Carregando)"
                : $"{slotTitle} • {deviceName} — {percentText}";

            Devices.Add(new TaskbarDeviceItem(
                Slot: item.Slot,
                SlotTitle: slotTitle,
                DeviceName: deviceName,
                IconGeometry: StreamGeometry.Parse(GetSvgPath(item.Slot)),
                PercentageValue: item.Percentage.Value,
                PercentageText: percentText,
                IsCharging: isCharging,
                StatusDescription: statusDesc,
                ToolTipText: toolTip));
        }

        if (openSlot is not null)
        {
            SelectedHudDevice = Devices.FirstOrDefault(d => d.Slot == openSlot.Value);
        }

        OnPropertyChanged(nameof(HasDevices));
    }

    public void ToggleHud(TaskbarDeviceItem item)
    {
        SelectedHudDevice = _selectedHudDevice?.Slot == item.Slot ? null : item;
    }

    public void CloseHud() => SelectedHudDevice = null;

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
