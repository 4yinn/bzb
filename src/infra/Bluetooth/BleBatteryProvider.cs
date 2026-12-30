using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;
using InTheHand.Bluetooth;

namespace Bzb.Infra.Bluetooth;

internal static class BleBatteryPayloadParser
{
    public static BatteryPercentage? TryParse(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty)
        {
            return null;
        }

        return BatteryPercentage.TryCreate(payload[0], out BatteryPercentage? percentage)
            ? percentage
            : null;
    }
}

internal sealed class BleBatteryProvider(TimeProvider timeProvider) : IPeripheralBatteryProvider
{
    private static readonly BluetoothUuid BatteryServiceUuid = BluetoothUuid.FromShortId(0x180F);
    private static readonly BluetoothUuid BatteryLevelCharacteristicUuid = BluetoothUuid.FromShortId(0x2A19);

    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

    public ConnectionType SupportedConnectionType => ConnectionType.BluetoothLe;
    public string ProviderName => nameof(BleBatteryProvider);

    public async Task<IReadOnlyList<BatteryReading>> ReadAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyCollection<BluetoothDevice> pairedDevices = await InTheHand.Bluetooth.Bluetooth.GetPairedDevicesAsync().ConfigureAwait(false);
        if (pairedDevices.Count == 0)
        {
            return [];
        }

        List<BatteryReading> readings = new(pairedDevices.Count);

        foreach (BluetoothDevice device in pairedDevices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            BatteryReading reading = await ReadDeviceBatteryAsync(device, cancellationToken).ConfigureAwait(false);
            readings.Add(reading);
        }

        return readings;
    }

    private async Task<BatteryReading> ReadDeviceBatteryAsync(BluetoothDevice device, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        PeripheralInfo peripheral = new(
            Id: PeripheralId.Create(device.Id),
            Name: string.IsNullOrWhiteSpace(device.Name) ? null : device.Name.Trim(),
            ConnectionType: ConnectionType.BluetoothLe,
            VendorId: null,
            ProductId: null);

        RemoteGattServer? gatt = device.Gatt;
        if (gatt is null)
        {
            return BatteryReading.Unsupported(peripheral, now);
        }

        bool connectedByUs = false;
        try
        {
            if (!gatt.IsConnected)
            {
                await gatt.ConnectAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                connectedByUs = gatt.IsConnected;
            }

            if (!gatt.IsConnected)
            {
                return BatteryReading.Disconnected(peripheral, now);
            }

            GattService? batteryService = await gatt
                .GetPrimaryServiceAsync(BatteryServiceUuid)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            if (batteryService is null)
            {
                return BatteryReading.Unsupported(peripheral, now);
            }

            GattCharacteristic? batteryLevelChar = await batteryService
                .GetCharacteristicAsync(BatteryLevelCharacteristicUuid)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            if (batteryLevelChar is null)
            {
                return BatteryReading.Unsupported(peripheral, now);
            }

            byte[]? rawValue = await batteryLevelChar
                .ReadValueAsync()
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            if (rawValue is null)
            {
                return BatteryReading.ReadError(peripheral, _timeProvider.GetUtcNow(), "Característica GATT 0x2A19 retornou payload nulo.");
            }

            BatteryPercentage? parsed = BleBatteryPayloadParser.TryParse(rawValue);
            if (parsed is null)
            {
                return BatteryReading.ReadError(peripheral, _timeProvider.GetUtcNow(), "Payload GATT 0x2A19 fora da faixa válida (0..100).");
            }

            return BatteryReading.Available(peripheral, parsed.Value, isCharging: null, _timeProvider.GetUtcNow());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return BatteryReading.ReadError(peripheral, _timeProvider.GetUtcNow(), ex.Message);
        }
        finally
        {
            if (connectedByUs && gatt.IsConnected)
            {
                try
                {
                    gatt.Disconnect();
                }
                catch
                {
                    // Ignora erro ao encerrar sessão GATT.
                }
            }
        }
    }
}
