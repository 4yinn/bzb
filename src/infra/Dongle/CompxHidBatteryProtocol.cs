using System.Buffers;
using Bzb.Domain.Models;
using HidSharp;
using HidSharp.Reports;

namespace Bzb.Infra.Dongle;

/// <summary>
/// Protocolo HID de 64 bytes (UsagePage 0xFF05, Report ID 0x08) usado por dongles
/// ATK / VXE NearLink (BITMOUSE, ex.: NK mouse NANO dongle 0x373B:0x1216).
/// </summary>
internal sealed class AtkNearLinkBitMouseProtocol : IHidBatteryProtocol
{
    private const int AtkVendorId = 0x373B;
    private const uint NearLinkUsagePage = 0xFF05;
    private const byte ReportId = 0x08;
    private const int PacketLength = 64;

    public string ProtocolName => nameof(AtkNearLinkBitMouseProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor)
    {
        if (device.VendorID != AtkVendorId)
        {
            return false;
        }

        bool hasNearLinkPage = descriptor.DeviceItems.Any(static item =>
            item.Usages.GetAllValues().Any(static u => (u >> 16) == NearLinkUsagePage));

        if (!hasNearLinkPage)
        {
            return false;
        }

        return descriptor.OutputReports.Any(static r => r.ReportID == ReportId) &&
               device.GetMaxOutputReportLength() >= PacketLength &&
               device.GetMaxInputReportLength() >= PacketLength;
    }

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Não foi possível abrir a interface HID NearLink (0xFF05).");
        }

        int outLen = Math.Max(PacketLength, device.GetMaxOutputReportLength());
        int inLen = Math.Max(PacketLength, device.GetMaxInputReportLength());
        byte[] request = ArrayPool<byte>.Shared.Rent(outLen);
        byte[] response = ArrayPool<byte>.Shared.Rent(inLen);

        try
        {
            using (stream)
            {
                stream.ReadTimeout = 500;
                stream.WriteTimeout = 500;

                Array.Clear(request, 0, outLen);
                request[0] = ReportId;
                request[1] = 0x7D;
                request[2] = 0x72;
                request[3] = 0x02;
                request[4] = 0x00;
                request[5] = 0x01;
                request[6] = 0x07;
                request[7] = 0x01;

                stream.Write(request, 0, outLen);

                for (int attempt = 0; attempt < 4; attempt++)
                {
                    Array.Clear(response, 0, inLen);
                    int read = stream.Read(response, 0, inLen);
                    if (read >= 10 && response[0] == ReportId && response[1] == 0x72 && response[5] == 0x07)
                    {
                        if (response[2] != 0x00)
                        {
                            return new HidBatteryParseResult(
                                Supported: true,
                                Percentage: null,
                                IsCharging: null,
                                ErrorMessage: "Mouse NearLink em repouso.");
                        }

                        int rawPercent = response[7];
                        if (BatteryPercentage.TryCreate(rawPercent, out BatteryPercentage? percentage))
                        {
                            return new HidBatteryParseResult(Supported: true, Percentage: percentage, IsCharging: null, ErrorMessage: null);
                        }

                        string hexPreview = Convert.ToHexString(response.AsSpan(0, Math.Min(16, read)));
                        return new HidBatteryParseResult(
                            Supported: true,
                            Percentage: null,
                            IsCharging: null,
                            ErrorMessage: $"Resposta NearLink 0xFF05 inesperada: {hexPreview}");
                    }
                }

                return new HidBatteryParseResult(
                    Supported: true,
                    Percentage: null,
                    IsCharging: null,
                    ErrorMessage: "Resposta NearLink 0xFF05 não recebida.");
            }
        }
        catch (TimeoutException)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Tempo esgotado na consulta NearLink 0xFF05 (mouse em repouso ou desconectado).");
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
}

/// <summary>
/// Protocolo HID de 17 bytes (Report ID 0x08, comando 0x04, checksum 0x55)
/// usado por dongles 2.4GHz baseados em Compx / Nordic / Areson (ATK, VGN, VXE, Redragon).
/// </summary>
internal sealed class CompxHidBatteryProtocol : IHidBatteryProtocol
{
    private const byte ReportId = 0x08;
    private const byte BatteryCommand = 0x04;
    private const byte ExpectedChecksumSum = 0x55;
    private const int PacketLength = 17;

    private static readonly HashSet<int> KnownVendorIds =
    [
        0x373B, // ATK / VGN / VXE
        0x3554, // Compx OEM (ATK / Redragon / Picun / Pichau / outros 2.4GHz)
        0x25A7, // Areson (Redragon / OEM)
        0x1D57, // Xenta / Compx OEM
        0x248A, // Maxxter / Telink OEM
        0x258A, // SinoWealth OEM
        0x320F, // Evision / OEM
        0x1EA7, // SHARKOON / OEM 2.4GHz
        0x093A, // PixArt OEM
        0x260D, // Dareu / OEM
        0x3151  // Royuan / OEM
    ];

    internal static bool IsKnownVendorId(int vendorId) => KnownVendorIds.Contains(vendorId);

    public string ProtocolName => nameof(CompxHidBatteryProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor)
    {
        if (!KnownVendorIds.Contains(device.VendorID))
        {
            return false;
        }

        bool hasOutputReport08 = descriptor.OutputReports.Any(static r => r.ReportID == ReportId);
        bool hasFeatureReport08 = descriptor.FeatureReports.Any(static r => r.ReportID == ReportId);

        return hasOutputReport08 || hasFeatureReport08;
    }

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Não foi possível abrir a interface HID do dongle.");
        }

        bool hasFeatureReport08 = descriptor.FeatureReports.Any(static r => r.ReportID == ReportId);
        bool hasOutputReport08 = descriptor.OutputReports.Any(static r => r.ReportID == ReportId);

        try
        {
            using (stream)
            {
                stream.ReadTimeout = 500;
                stream.WriteTimeout = 500;

                if (hasFeatureReport08)
                {
                    HidBatteryParseResult featureResult = TryReadViaFeatureReport(device, stream);
                    if (featureResult.Percentage is not null || !hasOutputReport08)
                    {
                        return featureResult;
                    }
                }

                if (hasOutputReport08)
                {
                    return TryReadViaOutputInputReport(device, stream);
                }

                return new HidBatteryParseResult(Supported: false, Percentage: null, IsCharging: null, ErrorMessage: null);
            }
        }
        catch (TimeoutException)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Tempo esgotado ao aguardar resposta de bateria do dongle (periférico em repouso ou desconectado).");
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: ex.Message);
        }
    }

    private static HidBatteryParseResult TryReadViaFeatureReport(HidDevice device, HidStream stream)
    {
        int featLen = Math.Max(PacketLength, device.GetMaxFeatureReportLength());
        byte[] buffer = ArrayPool<byte>.Shared.Rent(featLen);

        try
        {
            Array.Clear(buffer, 0, featLen);
            buffer[0] = ReportId;
            buffer[1] = BatteryCommand;
            buffer[16] = 0x49;

            stream.SetFeature(buffer, 0, featLen);

            Array.Clear(buffer, 0, featLen);
            buffer[0] = ReportId;
            stream.GetFeature(buffer, 0, featLen);

            return TryParseResponse(buffer.AsSpan(0, PacketLength));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private static HidBatteryParseResult TryReadViaOutputInputReport(HidDevice device, HidStream stream)
    {
        int outLen = Math.Max(PacketLength, device.GetMaxOutputReportLength());
        int inLen = Math.Max(PacketLength, device.GetMaxInputReportLength());
        byte[] request = ArrayPool<byte>.Shared.Rent(outLen);
        byte[] response = ArrayPool<byte>.Shared.Rent(inLen);

        try
        {
            Array.Clear(request, 0, outLen);
            request[0] = ReportId;
            request[1] = BatteryCommand;
            request[16] = 0x49;

            stream.Write(request, 0, outLen);

            for (int attempt = 0; attempt < 4; attempt++)
            {
                Array.Clear(response, 0, inLen);
                int bytesRead = stream.Read(response, 0, inLen);
                if (bytesRead >= PacketLength && response[0] == ReportId && response[1] == BatteryCommand)
                {
                    return TryParseResponse(response.AsSpan(0, PacketLength));
                }
            }

            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Resposta HID de bateria (0x08/0x04) não recebida após envio do comando.");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(request, clearArray: true);
            ArrayPool<byte>.Shared.Return(response, clearArray: true);
        }
    }

    internal static HidBatteryParseResult TryParseResponse(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < PacketLength)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Pacote HID menor que 17 bytes.");
        }

        if (packet[0] != ReportId || packet[1] != BatteryCommand)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Cabeçalho HID inesperado na resposta de bateria.");
        }

        int checksum = 0;
        for (int i = 0; i < PacketLength; i++)
        {
            checksum = (checksum + packet[i]) & 0xFF;
        }

        if (checksum != ExpectedChecksumSum)
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: "Checksum inválido na resposta HID de bateria.");
        }

        int rawPercent = packet[6];
        if (!BatteryPercentage.TryCreate(rawPercent, out BatteryPercentage? percentage))
        {
            return new HidBatteryParseResult(Supported: true, Percentage: null, IsCharging: null, ErrorMessage: $"Porcentagem HID fora da faixa válida: {rawPercent}.");
        }

        bool? isCharging = packet[7] switch
        {
            0x00 => false,
            0x01 => true,
            _ => null
        };

        return new HidBatteryParseResult(Supported: true, Percentage: percentage, IsCharging: isCharging, ErrorMessage: null);
    }
}
