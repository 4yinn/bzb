using System.Buffers;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;
using HidSharp;
using HidSharp.Reports;

namespace Bzb.Infra.Dongle;

internal readonly record struct HidBatteryParseResult(
    bool Supported,
    BatteryPercentage? Percentage,
    bool? IsCharging,
    string? ErrorMessage);

internal interface IHidBatteryProtocol
{
    string ProtocolName { get; }
    bool TryMatch(HidDevice device, ReportDescriptor descriptor);
    HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor);
}

internal sealed class StandardHidBatteryProtocol : IHidBatteryProtocol
{
    // USB HID Usage Page 0x06 (Generic Device Controls) -> Usage 0x20 (Battery Strength)
    private const uint BatteryStrengthUsage = 0x00060020;

    // USB HID Usage Page 0x85 (Battery System) -> Usage 0x66 (RemainingCapacity)
    private const uint RemainingCapacityUsage = 0x00850066;

    public string ProtocolName => nameof(StandardHidBatteryProtocol);

    public bool TryMatch(HidDevice device, ReportDescriptor descriptor) =>
        FindBatteryReport(descriptor.FeatureReports) is not null ||
        FindBatteryReport(descriptor.InputReports) is not null;

    public HidBatteryParseResult ReadBattery(HidDevice device, ReportDescriptor descriptor)
    {
        (Report Report, DataItem Item)? featureMatch = FindBatteryReport(descriptor.FeatureReports);
        if (featureMatch is not null)
        {
            return ReadBatteryFromFeatureReport(device, descriptor, featureMatch.Value.Report);
        }

        (Report Report, DataItem Item)? inputMatch = FindBatteryReport(descriptor.InputReports);
        if (inputMatch is not null)
        {
            return ReadBatteryFromInputReport(device, descriptor, inputMatch.Value.Report);
        }

        return new HidBatteryParseResult(Supported: false, Percentage: null, IsCharging: null, ErrorMessage: null);
    }

    private static HidBatteryParseResult ReadBatteryFromFeatureReport(
        HidDevice device,
        ReportDescriptor descriptor,
        Report report)
    {
        int bufferLength = device.GetMaxFeatureReportLength();
        if (bufferLength <= 0)
        {
            return new HidBatteryParseResult(Supported: false, Percentage: null, IsCharging: null, ErrorMessage: null);
        }

        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Não foi possível abrir o dispositivo HID para leitura de bateria.");
        }

        byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferLength);
        try
        {
            using (stream)
            {
                Array.Clear(buffer, 0, bufferLength);
                buffer[0] = report.ReportID;
                stream.GetFeature(buffer, 0, bufferLength);

                return ParseBatteryReport(descriptor, report, buffer);
            }
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private static HidBatteryParseResult ReadBatteryFromInputReport(
        HidDevice device,
        ReportDescriptor descriptor,
        Report report)
    {
        int bufferLength = device.GetMaxInputReportLength();
        if (bufferLength <= 0)
        {
            return new HidBatteryParseResult(Supported: false, Percentage: null, IsCharging: null, ErrorMessage: null);
        }

        if (!device.TryOpen(out HidStream? stream) || stream is null)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Não foi possível abrir o dispositivo HID para leitura de bateria (Input Report).");
        }

        byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferLength);
        try
        {
            using (stream)
            {
                stream.ReadTimeout = 300;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    Array.Clear(buffer, 0, bufferLength);
                    int read = stream.Read(buffer, 0, bufferLength);
                    if (read > 0 && (report.ReportID == 0 || buffer[0] == report.ReportID))
                    {
                        return ParseBatteryReport(descriptor, report, buffer);
                    }
                }

                return new HidBatteryParseResult(
                    Supported: true,
                    Percentage: null,
                    IsCharging: null,
                    ErrorMessage: "Relatório HID de bateria (Input Report) não recebido.");
            }
        }
        catch (TimeoutException)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Tempo esgotado ao aguardar relatório HID de bateria (Input Report).");
        }
        catch (Exception ex)
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private static HidBatteryParseResult ParseBatteryReport(
        ReportDescriptor descriptor,
        Report report,
        byte[] buffer)
    {
        var parser = descriptor.DeviceItems[0].CreateDeviceItemInputParser();
        if (!parser.TryParseReport(buffer, 0, report))
        {
            return new HidBatteryParseResult(
                Supported: true,
                Percentage: null,
                IsCharging: null,
                ErrorMessage: "Não foi possível interpretar o relatório HID de bateria.");
        }

        for (int i = 0; i < parser.ValueCount; i++)
        {
            DataValue value = parser.GetValue(i);
            uint usage = value.Usages.FirstOrDefault();
            if (usage is BatteryStrengthUsage or RemainingCapacityUsage)
            {
                int logicalValue = value.GetLogicalValue();
                BatteryPercentage? normalized = NormalizeToPercentage(
                    logicalValue,
                    value.DataItem.LogicalMinimum,
                    value.DataItem.LogicalMaximum);

                if (normalized is null)
                {
                    return new HidBatteryParseResult(
                        Supported: true,
                        Percentage: null,
                        IsCharging: null,
                        ErrorMessage: "Valor lógico de bateria HID inválido.");
                }

                return new HidBatteryParseResult(
                    Supported: true,
                    Percentage: normalized,
                    IsCharging: null,
                    ErrorMessage: null);
            }
        }

        return new HidBatteryParseResult(
            Supported: true,
            Percentage: null,
            IsCharging: null,
            ErrorMessage: "Campo de bateria não encontrado no relatório HID retornado.");
    }

    internal static BatteryPercentage? NormalizeToPercentage(int rawValue, int logicalMinimum, int logicalMaximum)
    {
        if (logicalMaximum <= logicalMinimum)
        {
            return null;
        }

        if (rawValue < logicalMinimum || rawValue > logicalMaximum)
        {
            return null;
        }

        double ratio = (double)(rawValue - logicalMinimum) / (logicalMaximum - logicalMinimum);
        int percent = (int)Math.Round(ratio * 100.0, MidpointRounding.AwayFromZero);

        return BatteryPercentage.TryCreate(percent, out BatteryPercentage? result) ? result : null;
    }

    private static (Report Report, DataItem Item)? FindBatteryReport(IEnumerable<Report> reports)
    {
        foreach (Report report in reports)
        {
            foreach (DataItem item in report.DataItems)
            {
                foreach (uint usage in item.Usages.GetAllValues())
                {
                    if (usage is BatteryStrengthUsage or RemainingCapacityUsage)
                    {
                        return (report, item);
                    }
                }
            }
        }

        return null;
    }
}

internal sealed class HidDongleBatteryProvider(
    IEnumerable<IHidBatteryProtocol> protocols,
    TimeProvider timeProvider) : IPeripheralBatteryProvider
{
    private readonly IReadOnlyList<IHidBatteryProtocol> _protocols = (protocols ?? throw new ArgumentNullException(nameof(protocols))).ToArray();
    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

    public ConnectionType SupportedConnectionType => ConnectionType.UsbDongle;
    public string ProviderName => nameof(HidDongleBatteryProvider);

    public Task<IReadOnlyList<BatteryReading>> ReadAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Dictionary<string, List<HidDevice>> groupedDevices = new(StringComparer.OrdinalIgnoreCase);

        foreach (HidDevice device in DeviceList.Local.GetHidDevices())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (device.VendorID <= 0 || device.ProductID <= 0)
            {
                continue;
            }

            string groupKey = BuildPhysicalDeviceKey(device);
            if (!groupedDevices.TryGetValue(groupKey, out List<HidDevice>? interfaces))
            {
                interfaces = [];
                groupedDevices[groupKey] = interfaces;
            }

            interfaces.Add(device);
        }

        List<BatteryReading> readings = new(groupedDevices.Count);

        foreach ((string groupKey, List<HidDevice> interfaces) in groupedDevices)
        {
            cancellationToken.ThrowIfCancellationRequested();

            HidDevice representative = interfaces[0];
            string? displayName = ResolveBestDeviceName(interfaces);

            PeripheralInfo peripheral = new(
                Id: PeripheralId.Create(groupKey),
                Name: displayName,
                ConnectionType: ConnectionType.UsbDongle,
                VendorId: representative.VendorID,
                ProductId: representative.ProductID);

            BatteryReading reading = TryReadBatteryFromInterfaces(peripheral, interfaces, cancellationToken);
            readings.Add(reading);
        }

        return Task.FromResult<IReadOnlyList<BatteryReading>>(readings);
    }

    private BatteryReading TryReadBatteryFromInterfaces(
        PeripheralInfo peripheral,
        List<HidDevice> interfaces,
        CancellationToken cancellationToken)
    {
        string? lastError = null;

        foreach (HidDevice device in interfaces)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ReportDescriptor? descriptor = TryReadReportDescriptor(device);
            if (descriptor is null)
            {
                continue;
            }

            foreach (IHidBatteryProtocol protocol in _protocols)
            {
                if (!protocol.TryMatch(device, descriptor))
                {
                    continue;
                }

                HidBatteryParseResult result = protocol.ReadBattery(device, descriptor);
                if (result.Percentage is not null)
                {
                    return BatteryReading.Available(
                        peripheral,
                        result.Percentage.Value,
                        result.IsCharging,
                        _timeProvider.GetUtcNow());
                }

                if (result.ErrorMessage is not null)
                {
                    lastError = result.ErrorMessage;
                }
            }
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        return lastError is not null
            ? BatteryReading.ReadError(peripheral, now, lastError)
            : BatteryReading.Unsupported(peripheral, now);
    }

    private static string BuildPhysicalDeviceKey(HidDevice device)
    {
        string? serial = TryGetSerialNumber(device);
        return serial is not null
            ? $"hid-{device.VendorID:X4}-{device.ProductID:X4}-{serial}"
            : $"hid-{device.VendorID:X4}-{device.ProductID:X4}";
    }

    private static string? ResolveBestDeviceName(List<HidDevice> interfaces)
    {
        foreach (HidDevice device in interfaces)
        {
            string? productName = TryGetProductName(device);
            if (productName is not null)
            {
                return productName;
            }
        }

        foreach (HidDevice device in interfaces)
        {
            string? friendlyName = TryGetDeviceName(device);
            if (friendlyName is not null)
            {
                return friendlyName;
            }
        }

        return null;
    }

    private static string? TryGetProductName(HidDevice device)
    {
        try
        {
            string name = device.GetProductName();
            return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetSerialNumber(HidDevice device)
    {
        try
        {
            string serial = device.GetSerialNumber();
            return string.IsNullOrWhiteSpace(serial) ? null : serial.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static ReportDescriptor? TryReadReportDescriptor(HidDevice device)
    {
        try
        {
            return device.GetReportDescriptor();
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetDeviceName(HidDevice device)
    {
        try
        {
            string name = device.GetFriendlyName();
            return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        }
        catch
        {
            return null;
        }
    }
}
