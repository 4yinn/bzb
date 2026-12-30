using Bzb.Application.Configuration;
using Bzb.Application.Monitoring;
using Bzb.Domain.Models;

namespace Bzb.Application.Bindings;

public sealed record ActiveTrayPeripheral(
    PeripheralSlotType Slot,
    PeripheralId Id,
    string? DisplayName,
    BatteryPercentage Percentage,
    BatteryLevelState LevelState,
    bool? IsCharging);

public interface IBoundPeripheralProjectionService
{
    IReadOnlyList<ActiveTrayPeripheral> ProjectActiveTrayPeripherals(
        IReadOnlyList<PeripheralSlotBinding> bindings,
        BatteryScanResult? latestScan,
        BatteryThresholdConfiguration thresholds);
}

public sealed class BoundPeripheralProjectionService : IBoundPeripheralProjectionService
{
    public IReadOnlyList<ActiveTrayPeripheral> ProjectActiveTrayPeripherals(
        IReadOnlyList<PeripheralSlotBinding> bindings,
        BatteryScanResult? latestScan,
        BatteryThresholdConfiguration thresholds)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(thresholds);

        if (latestScan is null || latestScan.Readings.Count == 0 || bindings.Count == 0)
        {
            return [];
        }

        Dictionary<string, BatteryReading> readingsById = new(latestScan.Readings.Count, StringComparer.Ordinal);
        foreach (BatteryReading reading in latestScan.Readings)
        {
            readingsById[reading.Peripheral.Id.Value] = reading;
        }

        List<ActiveTrayPeripheral> active = new(bindings.Count);

        foreach (PeripheralSlotBinding binding in bindings.OrderBy(static b => b.Slot))
        {
            if (binding.PeripheralId is null)
            {
                continue;
            }

            if (!readingsById.TryGetValue(binding.PeripheralId, out BatteryReading? reading))
            {
                continue;
            }

            if (reading.Status != BatteryReadStatus.Available || reading.Percentage is null)
            {
                continue;
            }

            BatteryLevelState levelState = reading.Percentage.Value.Classify(
                thresholds.LowBatteryPercent,
                thresholds.CriticalBatteryPercent);

            string? displayName = reading.Peripheral.Name ?? binding.LastKnownName;

            active.Add(new ActiveTrayPeripheral(
                Slot: binding.Slot,
                Id: reading.Peripheral.Id,
                DisplayName: displayName,
                Percentage: reading.Percentage.Value,
                LevelState: levelState,
                IsCharging: reading.IsCharging));
        }

        return active;
    }
}
