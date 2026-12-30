using Bzb.Domain.Models;
using Bzb.Infra.Bluetooth;
using Bzb.Infra.Dongle;
using Xunit;

namespace Bzb.Infra.Tests;

public sealed class BatteryPayloadParserTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(57, 57)]
    [InlineData(100, 100)]
    public void BleBatteryPayloadParser_ValidByte_ReturnsPercentage(byte raw, int expected)
    {
        BatteryPercentage? parsed = BleBatteryPayloadParser.TryParse([raw]);

        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed.Value.Value);
    }

    [Fact]
    public void BleBatteryPayloadParser_EmptyOrOutOfRange_ReturnsNullWithoutFallback()
    {
        Assert.Null(BleBatteryPayloadParser.TryParse([]));
        Assert.Null(BleBatteryPayloadParser.TryParse([101]));
        Assert.Null(BleBatteryPayloadParser.TryParse([255]));
    }

    [Theory]
    [InlineData(0, 0, 100, 0)]
    [InlineData(50, 0, 100, 50)]
    [InlineData(100, 0, 100, 100)]
    [InlineData(128, 0, 255, 50)]
    [InlineData(7, 0, 7, 100)]
    public void StandardHidBatteryProtocol_NormalizeToPercentage_ScalesLogicalRange(
        int raw,
        int min,
        int max,
        int expected)
    {
        BatteryPercentage? parsed = StandardHidBatteryProtocol.NormalizeToPercentage(raw, min, max);

        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed.Value.Value);
    }

    [Fact]
    public void StandardHidBatteryProtocol_NormalizeToPercentage_OutOfRangeOrInvalidBounds_ReturnsNull()
    {
        Assert.Null(StandardHidBatteryProtocol.NormalizeToPercentage(-1, 0, 100));
        Assert.Null(StandardHidBatteryProtocol.NormalizeToPercentage(101, 0, 100));
        Assert.Null(StandardHidBatteryProtocol.NormalizeToPercentage(50, 100, 100));
    }

    [Fact]
    public void CompxHidBatteryProtocol_ValidPacket_ParsesPercentageAndChargingState()
    {
        // ReportId=0x08, Cmd=0x04, Percent=0x50 (80%), Charging=0x01, Checksum=(0x55 - (0x08+0x04+0x50+0x01)) & 0xFF = 0xF8
        byte[] packet = [0x08, 0x04, 0x00, 0x00, 0x00, 0x00, 0x50, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xF8];

        HidBatteryParseResult result = CompxHidBatteryProtocol.TryParseResponse(packet);

        Assert.True(result.Supported);
        Assert.NotNull(result.Percentage);
        Assert.Equal(80, result.Percentage.Value.Value);
        Assert.True(result.IsCharging);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public void CompxHidBatteryProtocol_InvalidChecksum_ReturnsNullPercentageAndError()
    {
        byte[] packet = [0x08, 0x04, 0x00, 0x00, 0x00, 0x00, 0x50, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

        HidBatteryParseResult result = CompxHidBatteryProtocol.TryParseResponse(packet);

        Assert.Null(result.Percentage);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public void LogitechHidPlusPlus_ValidUnifiedPacket_ParsesPercentageAndCharging()
    {
        byte[] packet = [0x11, 0xFF, 0x05, 0x1A, 72, 0x00, 0x01];

        HidBatteryParseResult result = LogitechHidPlusPlusBatteryProtocol.TryParseBatteryResponse(packet, isUnified: true);

        Assert.Equal(72, result.Percentage?.Value);
        Assert.True(result.IsCharging);
    }

    [Fact]
    public void RazerHidBatteryProtocol_ValidResponse_ScalesFrom255ToPercentage()
    {
        byte[] payload = new byte[90];
        payload[0] = 0x02; // Success
        payload[9] = 128;  // ~50%

        HidBatteryParseResult result = RazerHidBatteryProtocol.TryParseResponse(payload);

        Assert.Equal(50, result.Percentage?.Value);
    }

    [Fact]
    public void CorsairHidBatteryProtocol_ValidResponse_ConvertsTenthsToPercentage()
    {
        byte[] packet = [0x00, 0x08, 0x02, 0x0F, 0x52, 0x03]; // 850 -> 85%

        HidBatteryParseResult result = CorsairHidBatteryProtocol.TryParseResponse(packet);

        Assert.Equal(85, result.Percentage?.Value);
    }

    [Fact]
    public void SteelSeriesHidBatteryProtocol_ValidResponse_ParsesPercentageAndCharging()
    {
        byte[] packet = [0x00, 0xB0, 64, 0x00];

        HidBatteryParseResult result = SteelSeriesHidBatteryProtocol.TryParseResponse(packet);

        Assert.Equal(64, result.Percentage?.Value);
        Assert.False(result.IsCharging);
    }

    [Fact]
    public void HyperXHidBatteryProtocol_ValidResponse_ParsesPercentage()
    {
        byte[] packet = [0x21, 0xBB, 0x0B, 89, 0x00];

        HidBatteryParseResult result = HyperXHidBatteryProtocol.TryParseResponse(packet);

        Assert.Equal(89, result.Percentage?.Value);
    }
}
