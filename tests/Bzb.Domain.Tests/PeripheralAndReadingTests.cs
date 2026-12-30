using Bzb.Domain.Models;
using Xunit;

namespace Bzb.Domain.Tests;

public sealed class PeripheralAndReadingTests
{
    [Fact]
    public void PeripheralId_Create_WithValidValue_TrimsAndStores()
    {
        PeripheralId id = PeripheralId.Create("  ble-aa:bb:cc  ");

        Assert.Equal("ble-aa:bb:cc", id.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void PeripheralId_Create_WithEmptyOrWhitespace_ThrowsArgumentException(string value)
    {
        Assert.Throws<ArgumentException>(() => PeripheralId.Create(value));
    }

    [Fact]
    public void BatteryReading_PreservesNullPercentageAndNullIsCharging_WhenUnsupported()
    {
        PeripheralInfo peripheral = new(
            PeripheralId.Create("hid-046d-c52b"),
            Name: null,
            ConnectionType.UsbDongle,
            VendorId: 0x046D,
            ProductId: 0xC52B);

        DateTimeOffset now = new(2026, 12, 29, 23, 0, 0, TimeSpan.Zero);

        BatteryReading reading = BatteryReading.Unsupported(peripheral, now);

        Assert.Null(reading.Percentage);
        Assert.Null(reading.IsCharging);
        Assert.Equal(BatteryReadStatus.Unsupported, reading.Status);
        Assert.Null(reading.ErrorSummary);
    }

    [Fact]
    public void BatteryReading_ReadError_PreservesNullValuesAndStoresReason()
    {
        PeripheralInfo peripheral = new(
            PeripheralId.Create("ble-device-1"),
            Name: "Mouse BLE",
            ConnectionType.BluetoothLe,
            VendorId: null,
            ProductId: null);

        DateTimeOffset now = new(2026, 12, 29, 23, 0, 0, TimeSpan.Zero);

        BatteryReading reading = BatteryReading.ReadError(peripheral, now, "GATT read failed");

        Assert.Null(reading.Percentage);
        Assert.Null(reading.IsCharging);
        Assert.Equal(BatteryReadStatus.ReadError, reading.Status);
        Assert.Equal("GATT read failed", reading.ErrorSummary);
    }
}
