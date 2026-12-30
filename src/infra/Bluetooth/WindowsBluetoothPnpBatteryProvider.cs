using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;

namespace Bzb.Infra.Bluetooth;

/// <summary>
/// Lê o nível de bateria de periféricos Bluetooth (incluindo headsets Bluetooth Classic / HFP
/// que não expõem o serviço BLE GATT 0x180F) diretamente da propriedade PnP do Windows
/// DEVPKEY_Bluetooth_Battery ({104EA319-6EE2-4701-BD47-8DDBF425BBE5}, 2).
/// </summary>
internal sealed partial class WindowsBluetoothPnpBatteryProvider(TimeProvider timeProvider) : IPeripheralBatteryProvider
{
    private const uint DigcfPresent = 0x00000002;
    private const uint DigcfAllClasses = 0x00000004;
    private const uint DevPropTypeByte = 0x00000003;
    private const uint DevPropTypeString = 0x00000012;

    private static readonly DevPropKey DevpkeyBluetoothBattery = new(
        new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),
        2);

    private static readonly DevPropKey DevpkeyDeviceFriendlyName = new(
        new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        14);

    private static readonly DevPropKey DevpkeyName = new(
        new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"),
        10);

    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

    public ConnectionType SupportedConnectionType => ConnectionType.BluetoothLe;
    public string ProviderName => nameof(WindowsBluetoothPnpBatteryProvider);

    public Task<IReadOnlyList<BatteryReading>> ReadAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult<IReadOnlyList<BatteryReading>>([]);
        }

        IReadOnlyList<BatteryReading> readings = ReadWindowsBluetoothPnpDevices(cancellationToken);
        return Task.FromResult(readings);
    }

    internal static BatteryPercentage? TryParseBatteryProperty(ReadOnlySpan<byte> rawBytes, uint propertyType)
    {
        if (propertyType != DevPropTypeByte || rawBytes.IsEmpty)
        {
            return null;
        }

        return BatteryPercentage.TryCreate(rawBytes[0], out BatteryPercentage? percentage)
            ? percentage
            : null;
    }

    internal static string? TryExtractBluetoothAddress(string? instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            return null;
        }

        Match match = BluetoothAddressRegex().Match(instanceId);
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    private IReadOnlyList<BatteryReading> ReadWindowsBluetoothPnpDevices(CancellationToken cancellationToken)
    {
        nint deviceInfoSet = SetupDiGetClassDevsW(
            nint.Zero,
            null,
            nint.Zero,
            DigcfAllClasses | DigcfPresent);

        if (deviceInfoSet == nint.Zero || deviceInfoSet == new nint(-1))
        {
            return [];
        }

        try
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            Dictionary<string, BatteryReading> byKey = new(StringComparer.OrdinalIgnoreCase);

            SpDevInfoData devInfoData = new()
            {
                cbSize = (uint)Marshal.SizeOf<SpDevInfoData>()
            };

            uint index = 0;
            while (SetupDiEnumDeviceInfo(deviceInfoSet, index++, ref devInfoData))
            {
                cancellationToken.ThrowIfCancellationRequested();

                BatteryPercentage? percentage = TryReadBatteryPercentage(deviceInfoSet, ref devInfoData);
                if (percentage is null)
                {
                    continue;
                }

                string? instanceId = TryGetDeviceInstanceId(deviceInfoSet, ref devInfoData);
                string? btAddress = TryExtractBluetoothAddress(instanceId);
                string key = btAddress is not null
                    ? $"bt-pnp-{btAddress}"
                    : !string.IsNullOrWhiteSpace(instanceId)
                        ? $"bt-pnp-{instanceId}"
                        : $"bt-pnp-{index}";

                if (byKey.ContainsKey(key))
                {
                    continue;
                }

                string? name = TryReadStringProperty(deviceInfoSet, ref devInfoData, DevpkeyDeviceFriendlyName)
                    ?? TryReadStringProperty(deviceInfoSet, ref devInfoData, DevpkeyName);

                PeripheralInfo peripheral = new(
                    Id: PeripheralId.Create(key),
                    Name: string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                    ConnectionType: ConnectionType.BluetoothLe,
                    VendorId: null,
                    ProductId: null);

                byKey[key] = BatteryReading.Available(peripheral, percentage.Value, isCharging: null, now);
            }

            return [.. byKey.Values];
        }
        finally
        {
            _ = SetupDiDestroyDeviceInfoList(deviceInfoSet);
        }
    }

    private static BatteryPercentage? TryReadBatteryPercentage(nint deviceInfoSet, ref SpDevInfoData devInfoData)
    {
        DevPropKey key = DevpkeyBluetoothBattery;
        byte[] buffer = new byte[16];
        if (!SetupDiGetDevicePropertyW(
                deviceInfoSet,
                ref devInfoData,
                ref key,
                out uint propertyType,
                buffer,
                (uint)buffer.Length,
                out uint requiredSize,
                0))
        {
            return null;
        }

        int count = (int)Math.Min(requiredSize, (uint)buffer.Length);
        return TryParseBatteryProperty(buffer.AsSpan(0, count), propertyType);
    }

    private static string? TryReadStringProperty(nint deviceInfoSet, ref SpDevInfoData devInfoData, DevPropKey key)
    {
        _ = SetupDiGetDevicePropertyW(
            deviceInfoSet,
            ref devInfoData,
            ref key,
            out uint propertyType,
            null,
            0,
            out uint requiredSize,
            0);

        if (requiredSize == 0 || propertyType != DevPropTypeString)
        {
            return null;
        }

        byte[] buffer = new byte[requiredSize];
        if (!SetupDiGetDevicePropertyW(
                deviceInfoSet,
                ref devInfoData,
                ref key,
                out propertyType,
                buffer,
                (uint)buffer.Length,
                out _,
                0))
        {
            return null;
        }

        if (propertyType != DevPropTypeString)
        {
            return null;
        }

        string text = System.Text.Encoding.Unicode.GetString(buffer).TrimEnd('\0');
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static string? TryGetDeviceInstanceId(nint deviceInfoSet, ref SpDevInfoData devInfoData)
    {
        char[] buffer = new char[512];
        if (!SetupDiGetDeviceInstanceIdW(
                deviceInfoSet,
                ref devInfoData,
                buffer,
                (uint)buffer.Length,
                out uint requiredSize))
        {
            return null;
        }

        int length = (int)Math.Min(requiredSize, (uint)buffer.Length);
        string text = new string(buffer, 0, length).TrimEnd('\0');
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    [GeneratedRegex(@"(?:DEV_|&|_)([0-9A-Fa-f]{12})(?:&|_|$)", RegexOptions.CultureInvariant)]
    private static partial Regex BluetoothAddressRegex();

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevInfoData
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public nuint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey(Guid fmtId, uint pid)
    {
        public Guid FmtId = fmtId;
        public uint Pid = pid;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetupDiGetClassDevsW(
        nint classGuid,
        string? enumerator,
        nint hwndParent,
        uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(
        nint deviceInfoSet,
        uint memberIndex,
        ref SpDevInfoData deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDevicePropertyW(
        nint deviceInfoSet,
        ref SpDevInfoData deviceInfoData,
        ref DevPropKey propertyKey,
        out uint propertyType,
        byte[]? propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize,
        uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInstanceIdW(
        nint deviceInfoSet,
        ref SpDevInfoData deviceInfoData,
        [Out] char[] deviceInstanceId,
        uint deviceInstanceIdSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(nint deviceInfoSet);
}
