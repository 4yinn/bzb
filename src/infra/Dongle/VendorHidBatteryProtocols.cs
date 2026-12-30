using System.Buffers;
using Bzb.Domain.Models;
using HidSharp;
using HidSharp.Reports;

namespace Bzb.Infra.Dongle;

/// <summary>
/// Logitech HID++ 2.0 (VID 0x046D) — Lightspeed, Unifying e Bolt.
/// Consulta Unified Battery (0x1004) ou Battery Status (0x1000) via Report ID 0x10 / 0x11.
/// </summary>
internal sealed class LogitechHidPlusPlusBatteryProtocol : IHidBatteryProtocol
{
    private const int LogitechVendorId = 0x046D;
    private const byte ShortReportId = 0x10;
    private const byte LongReportId = 0x11;
    private const int ShortReportLength = 7;
    private const int LongReportLength = 20;
    private const byte SoftwareId = 0x0A;

    private const ushort FeatureUnifiedBattery = 0x1004;
    private const ushort FeatureBatteryStatus = 0x1000;

    public string ProtocolName => nameof(LogitechHidPlusPlusBatteryProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor)
    {
        if (device.VendorID != LogitechVendorId)
        {
            return false;
        }

        return descriptor.OutputReports.Any(static r => r.ReportID is ShortReportId or LongReportId) &&
               descriptor.InputReports.Any(static r => r.ReportID is ShortReportId or LongReportId);
    }

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Não foi possível abrir a interface HID++ Logitech.");
        }

        bool useLong = descriptor.OutputReports.Any(static r => r.ReportID == LongReportId) &&
                       device.GetMaxOutputReportLength() >= LongReportLength;

        byte reportId = useLong ? LongReportId : ShortReportId;
        int reportLength = useLong
            ? Math.Max(LongReportLength, device.GetMaxOutputReportLength())
            : Math.Max(ShortReportLength, device.GetMaxOutputReportLength());

        try
        {
            using (stream)
            {
                stream.ReadTimeout = 400;
                stream.WriteTimeout = 400;

                // 0xFF = dispositivo direto / Lightspeed; 0x01 = primeiro slot de receptor Unifying/Bolt
                ReadOnlySpan<byte> deviceIndices = [0xFF, 0x01];
                foreach (byte deviceIndex in deviceIndices)
                {
                    byte? unifiedIndex = TryGetFeatureIndex(stream, reportId, reportLength, deviceIndex, FeatureUnifiedBattery);
                    if (unifiedIndex is not null)
                    {
                        HidBatteryParseResult result = TryReadBatteryFeature(stream, reportId, reportLength, deviceIndex, unifiedIndex.Value, isUnified: true);
                        if (result.Percentage is not null)
                        {
                            return result;
                        }
                    }

                    byte? legacyIndex = TryGetFeatureIndex(stream, reportId, reportLength, deviceIndex, FeatureBatteryStatus);
                    if (legacyIndex is not null)
                    {
                        HidBatteryParseResult result = TryReadBatteryFeature(stream, reportId, reportLength, deviceIndex, legacyIndex.Value, isUnified: false);
                        if (result.Percentage is not null)
                        {
                            return result;
                        }
                    }
                }

                return new HidBatteryParseResult(Supported: false, Percentage: null, IsCharging: null, ErrorMessage: null);
            }
        }
        catch (TimeoutException)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Tempo esgotado na consulta Logitech HID++.");
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: ex.Message);
        }
    }

    private static byte? TryGetFeatureIndex(HidStream stream, byte reportId, int reportLength, byte deviceIndex, ushort featureId)
    {
        byte[] request = ArrayPool<byte>.Shared.Rent(reportLength);
        byte[] response = ArrayPool<byte>.Shared.Rent(Math.Max(LongReportLength, reportLength));

        try
        {
            Array.Clear(request, 0, reportLength);
            request[0] = reportId;
            request[1] = deviceIndex;
            request[2] = 0x00; // Root feature
            request[3] = SoftwareId; // Function 0 (GetFeature) | SoftwareId
            request[4] = (byte)(featureId >> 8);
            request[5] = (byte)(featureId & 0xFF);

            stream.Write(request, 0, reportLength);

            for (int attempt = 0; attempt < 3; attempt++)
            {
                Array.Clear(response, 0, response.Length);
                int read = stream.Read(response, 0, response.Length);
                if (read >= ShortReportLength && response[1] == deviceIndex && response[2] == 0x00 && response[4] != 0x00)
                {
                    return response[4];
                }
            }

            return null;
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(request, clearArray: true);
            ArrayPool<byte>.Shared.Return(response, clearArray: true);
        }
    }

    private static HidBatteryParseResult TryReadBatteryFeature(
        HidStream stream,
        byte reportId,
        int reportLength,
        byte deviceIndex,
        byte featureIndex,
        bool isUnified)
    {
        byte[] request = ArrayPool<byte>.Shared.Rent(reportLength);
        byte[] response = ArrayPool<byte>.Shared.Rent(Math.Max(LongReportLength, reportLength));

        try
        {
            Array.Clear(request, 0, reportLength);
            request[0] = reportId;
            request[1] = deviceIndex;
            request[2] = featureIndex;
            request[3] = (byte)((isUnified ? 0x10 : 0x00) | SoftwareId);

            stream.Write(request, 0, reportLength);

            for (int attempt = 0; attempt < 3; attempt++)
            {
                Array.Clear(response, 0, response.Length);
                int read = stream.Read(response, 0, response.Length);
                if (read >= ShortReportLength && response[1] == deviceIndex && response[2] == featureIndex)
                {
                    return TryParseBatteryResponse(response.AsSpan(0, read), isUnified);
                }
            }

            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Resposta HID++ de bateria não recebida.");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(request, clearArray: true);
            ArrayPool<byte>.Shared.Return(response, clearArray: true);
        }
    }

    internal static HidBatteryParseResult TryParseBatteryResponse(ReadOnlySpan<byte> packet, bool isUnified)
    {
        if (packet.Length < ShortReportLength)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Pacote HID++ incompleto.");
        }

        int rawPercent = packet[4];
        if (!BatteryPercentage.TryCreate(rawPercent, out BatteryPercentage? percentage))
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: $"Porcentagem Logitech HID++ inválida: {rawPercent}.");
        }

        byte statusByte = packet[6];
        bool? isCharging = isUnified
            ? statusByte is 1 or 2 or 3
            : statusByte is 1 or 2;

        return new HidBatteryParseResult(Supported: true, Percentage: percentage, IsCharging: isCharging, ErrorMessage: null);
    }
}

/// <summary>
/// Razer (VID 0x1532) — Feature Report de 90 bytes (Command Class 0x07, Command ID 0x80).
/// </summary>
internal sealed class RazerHidBatteryProtocol : IHidBatteryProtocol
{
    private const int RazerVendorId = 0x1532;
    private const int RazerReportSize = 90;

    public string ProtocolName => nameof(RazerHidBatteryProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor) =>
        device.VendorID == RazerVendorId &&
        device.GetMaxFeatureReportLength() >= RazerReportSize;

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Não foi possível abrir a interface HID Razer.");
        }

        int len = Math.Max(RazerReportSize + 1, device.GetMaxFeatureReportLength());
        byte[] buffer = ArrayPool<byte>.Shared.Rent(len);

        try
        {
            using (stream)
            {
                Array.Clear(buffer, 0, len);
                // Report ID 0x00 no índice 0; payload Razer (90 bytes) nos índices 1..90
                buffer[0] = 0x00;
                buffer[2] = 0x1F; // Transaction ID
                buffer[6] = 0x02; // Data size
                buffer[7] = 0x07; // Command class: Power
                buffer[8] = 0x80; // Command id: Get battery level
                buffer[89] = ComputeCrc(buffer.AsSpan(1, RazerReportSize));

                stream.SetFeature(buffer, 0, len);
                Thread.Sleep(40);

                Array.Clear(buffer, 0, len);
                buffer[0] = 0x00;
                stream.GetFeature(buffer, 0, len);

                return TryParseResponse(buffer.AsSpan(1, RazerReportSize));
            }
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    internal static byte ComputeCrc(ReadOnlySpan<byte> payload90)
    {
        byte crc = 0;
        for (int i = 2; i < 88; i++)
        {
            crc ^= payload90[i];
        }

        return crc;
    }

    internal static HidBatteryParseResult TryParseResponse(ReadOnlySpan<byte> payload90)
    {
        if (payload90.Length < RazerReportSize || payload90[0] != 0x02)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Resposta Razer HID inválida ou dispositivo em repouso.");
        }

        int scaled = (int)Math.Round(payload90[9] * 100.0 / 255.0, MidpointRounding.AwayFromZero);
        if (!BatteryPercentage.TryCreate(scaled, out BatteryPercentage? percentage))
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Porcentagem Razer fora da faixa.");
        }

        return new HidBatteryParseResult(Supported: true, Percentage: percentage, IsCharging: null, ErrorMessage: null);
    }
}

/// <summary>
/// Corsair Slipstream (VID 0x1B1C) — GetProperty Battery Level (0x02 / 0x0F, escala 0..1000).
/// </summary>
internal sealed class CorsairHidBatteryProtocol : IHidBatteryProtocol
{
    private const int CorsairVendorId = 0x1B1C;
    private const int PacketLength = 64;

    public string ProtocolName => nameof(CorsairHidBatteryProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor)
    {
        if (device.VendorID != CorsairVendorId)
        {
            return false;
        }

        bool hasVendorPage = descriptor.DeviceItems.Any(static item =>
            item.Usages.GetAllValues().Any(static u => (u >> 16) is 0xFF42 or >= 0xFF00));

        return hasVendorPage &&
               device.GetMaxOutputReportLength() >= PacketLength &&
               device.GetMaxInputReportLength() >= PacketLength;
    }

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Não foi possível abrir a interface HID Corsair.");
        }

        int outLen = device.GetMaxOutputReportLength();
        int inLen = device.GetMaxInputReportLength();
        byte[] request = ArrayPool<byte>.Shared.Rent(outLen);
        byte[] response = ArrayPool<byte>.Shared.Rent(inLen);

        try
        {
            using (stream)
            {
                stream.ReadTimeout = 400;
                stream.WriteTimeout = 400;

                Array.Clear(request, 0, outLen);
                request[0] = 0x00;
                request[1] = 0x08; // Device handle
                request[2] = 0x02; // Read property
                request[3] = 0x0F; // Battery level property

                stream.Write(request, 0, outLen);

                Array.Clear(response, 0, inLen);
                int read = stream.Read(response, 0, inLen);
                return TryParseResponse(response.AsSpan(0, read));
            }
        }
        catch (TimeoutException)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Tempo esgotado ao consultar bateria Corsair Slipstream.");
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(request, clearArray: true);
            ArrayPool<byte>.Shared.Return(response, clearArray: true);
        }
    }

    internal static HidBatteryParseResult TryParseResponse(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 6 || packet[2] != 0x02)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Resposta Corsair HID inválida.");
        }

        int rawTenths = packet[4] | (packet[5] << 8);
        if (rawTenths is < 0 or > 1000)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: $"Valor Corsair fora da faixa: {rawTenths}.");
        }

        int percent = (int)Math.Round(rawTenths / 10.0, MidpointRounding.AwayFromZero);
        return BatteryPercentage.TryCreate(percent, out BatteryPercentage? result)
            ? new HidBatteryParseResult(Supported: true, Percentage: result, IsCharging: null, ErrorMessage: null)
            : new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Porcentagem Corsair inválida.");
    }
}

/// <summary>
/// SteelSeries (VID 0x1038) — Arctis / Aerox / Rival / Apex via interface vendor HID.
/// </summary>
internal sealed class SteelSeriesHidBatteryProtocol : IHidBatteryProtocol
{
    private const int SteelSeriesVendorId = 0x1038;

    public string ProtocolName => nameof(SteelSeriesHidBatteryProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor)
    {
        if (device.VendorID != SteelSeriesVendorId)
        {
            return false;
        }

        bool hasVendorPage = descriptor.DeviceItems.Any(static item =>
            item.Usages.GetAllValues().Any(static u => (u >> 16) >= 0xFF00));

        return hasVendorPage &&
               device.GetMaxOutputReportLength() >= 16 &&
               device.GetMaxInputReportLength() >= 16;
    }

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Não foi possível abrir a interface HID SteelSeries.");
        }

        int outLen = device.GetMaxOutputReportLength();
        int inLen = device.GetMaxInputReportLength();
        byte[] request = ArrayPool<byte>.Shared.Rent(outLen);
        byte[] response = ArrayPool<byte>.Shared.Rent(inLen);

        try
        {
            using (stream)
            {
                stream.ReadTimeout = 400;
                stream.WriteTimeout = 400;

                Array.Clear(request, 0, outLen);
                request[0] = 0x00;
                request[1] = 0xB0; // Battery status query (Arctis / Nova / Aerox)

                stream.Write(request, 0, outLen);

                Array.Clear(response, 0, inLen);
                int read = stream.Read(response, 0, inLen);
                return TryParseResponse(response.AsSpan(0, read));
            }
        }
        catch (TimeoutException)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Tempo esgotado ao consultar bateria SteelSeries.");
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(request, clearArray: true);
            ArrayPool<byte>.Shared.Return(response, clearArray: true);
        }
    }

    internal static HidBatteryParseResult TryParseResponse(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 4 || packet[1] != 0xB0)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Resposta SteelSeries HID inválida.");
        }

        int rawPercent = packet[2];
        if (!BatteryPercentage.TryCreate(rawPercent, out BatteryPercentage? percentage))
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: $"Porcentagem SteelSeries inválida: {rawPercent}.");
        }

        bool? isCharging = packet[3] switch
        {
            0x00 => false,
            0x01 => true,
            _ => null
        };

        return new HidBatteryParseResult(Supported: true, Percentage: percentage, IsCharging: isCharging, ErrorMessage: null);
    }
}

/// <summary>
/// HyperX Wireless (VID 0x03F0 HP / 0x0951 Kingston) — Cloud Alpha Wireless, Cloud II Wireless, Cloud Flight.
/// Comando HID 0x21 0xBB 0x0B na interface vendor-defined.
/// </summary>
internal sealed class HyperXHidBatteryProtocol : IHidBatteryProtocol
{
    private const int HpHyperXVendorId = 0x03F0;
    private const int KingstonHyperXVendorId = 0x0951;

    public string ProtocolName => nameof(HyperXHidBatteryProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor)
    {
        if (device.VendorID is not (HpHyperXVendorId or KingstonHyperXVendorId))
        {
            return false;
        }

        bool hasVendorPage = descriptor.DeviceItems.Any(static item =>
            item.Usages.GetAllValues().Any(static u => (u >> 16) >= 0xFF00));

        return hasVendorPage &&
               device.GetMaxOutputReportLength() >= 20 &&
               device.GetMaxInputReportLength() >= 20;
    }

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Não foi possível abrir a interface HID HyperX.");
        }

        int outLen = device.GetMaxOutputReportLength();
        int inLen = device.GetMaxInputReportLength();
        byte[] request = ArrayPool<byte>.Shared.Rent(outLen);
        byte[] response = ArrayPool<byte>.Shared.Rent(inLen);

        try
        {
            using (stream)
            {
                stream.ReadTimeout = 400;
                stream.WriteTimeout = 400;

                Array.Clear(request, 0, outLen);
                request[0] = 0x21;
                request[1] = 0xBB;
                request[2] = 0x0B;

                stream.Write(request, 0, outLen);

                Array.Clear(response, 0, inLen);
                int read = stream.Read(response, 0, inLen);
                return TryParseResponse(response.AsSpan(0, read));
            }
        }
        catch (TimeoutException)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Tempo esgotado ao consultar bateria HyperX.");
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(request, clearArray: true);
            ArrayPool<byte>.Shared.Return(response, clearArray: true);
        }
    }

    internal static HidBatteryParseResult TryParseResponse(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 4 || packet[0] != 0x21 || packet[1] != 0xBB)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Resposta HyperX HID inválida.");
        }

        int rawPercent = packet[3];
        if (!BatteryPercentage.TryCreate(rawPercent, out BatteryPercentage? percentage))
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: $"Porcentagem HyperX inválida: {rawPercent}.");
        }

        return new HidBatteryParseResult(Supported: true, Percentage: percentage, IsCharging: null, ErrorMessage: null);
    }
}
