using Bzb.Application.Bindings;
using Bzb.Application.Configuration;
using Bzb.Application.Monitoring;
using Bzb.Domain.Models;
using Xunit;

namespace Bzb.Application.Tests;

public sealed class BoundPeripheralProjectionServiceTests
{
    private readonly BoundPeripheralProjectionService _service = new();
    private readonly BatteryThresholdConfiguration _thresholds = new(LowBatteryPercent: 20, CriticalBatteryPercent: 10);

    [Fact]
    public void ProjectActiveTrayPeripherals_WhenNothingBound_ReturnsEmptyEvenIfDevicesConnected()
    {
        IReadOnlyList<PeripheralSlotBinding> bindings = AppConfigurationDefaults.CreateInitial().DeviceBindings;
        BatteryScanResult scan = CreateScan(
            CreateReading("mouse-1", "Mouse X", 80, BatteryReadStatus.Available));

        IReadOnlyList<ActiveTrayPeripheral> active = _service.ProjectActiveTrayPeripherals(bindings, scan, _thresholds);

        Assert.Empty(active);
    }

    [Fact]
    public void ProjectActiveTrayPeripherals_OnlyIncludesBoundAndConnectedDevicesOrderedBySlot()
    {
        IReadOnlyList<PeripheralSlotBinding> bindings = AppConfigurationDefaults.CreateInitial().DeviceBindings;
        bindings = PeripheralBindingManager.Bind(bindings, PeripheralSlotType.Headset, "headset-1", "Sony WH");
        bindings = PeripheralBindingManager.Bind(bindings, PeripheralSlotType.Mouse, "mouse-1", "G Pro");
        bindings = PeripheralBindingManager.Bind(bindings, PeripheralSlotType.Keyboard, "kb-1", "Keychron");

        BatteryScanResult scan = CreateScan(
            CreateReading("headset-1", "Sony WH", 65, BatteryReadStatus.Available),
            CreateReading("mouse-1", "G Pro", 10, BatteryReadStatus.Available),
            CreateReading("kb-1", "Keychron", null, BatteryReadStatus.Disconnected),
            CreateReading("unbound-99", "Outro", 90, BatteryReadStatus.Available));

        IReadOnlyList<ActiveTrayPeripheral> active = _service.ProjectActiveTrayPeripherals(bindings, scan, _thresholds);

        Assert.Equal(2, active.Count);
        Assert.Equal(PeripheralSlotType.Mouse, active[0].Slot);
        Assert.Equal(10, active[0].Percentage.Value);
        Assert.Equal(BatteryLevelState.Critical, active[0].LevelState);

        Assert.Equal(PeripheralSlotType.Headset, active[1].Slot);
        Assert.Equal(65, active[1].Percentage.Value);
        Assert.Equal(BatteryLevelState.Normal, active[1].LevelState);
    }

    private static BatteryScanResult CreateScan(params BatteryReading[] readings)
    {
        DateTimeOffset now = new(2026, 12, 29, 23, 30, 0, TimeSpan.Zero);
        return new BatteryScanResult(readings, [], now, now.AddSeconds(60), FromCache: false);
    }

    private static BatteryReading CreateReading(string id, string? name, int? percent, BatteryReadStatus status)
    {
        PeripheralInfo peripheral = new(PeripheralId.Create(id), name, ConnectionType.BluetoothLe, null, null);
        DateTimeOffset now = new(2026, 12, 29, 23, 30, 0, TimeSpan.Zero);

        return status == BatteryReadStatus.Available && percent is not null
            ? BatteryReading.Available(peripheral, BatteryPercentage.Create(percent.Value), isCharging: null, now)
            : BatteryReading.Disconnected(peripheral, now);
    }
}
