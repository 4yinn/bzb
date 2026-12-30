using Bzb.Application.Bindings;
using Bzb.Domain.Models;

namespace Bzb.Application.Notifications;

public sealed class BatteryNotificationEvaluator
{
    private readonly Dictionary<PeripheralSlotType, BatteryLevelState> _notifiedStateBySlot = [];

    public IReadOnlyList<BatteryNotification> Evaluate(IReadOnlyList<ActiveTrayPeripheral> activePeripherals)
    {
        ArgumentNullException.ThrowIfNull(activePeripherals);

        HashSet<PeripheralSlotType> activeSlots = [];
        List<BatteryNotification> notifications = [];

        foreach (ActiveTrayPeripheral peripheral in activePeripherals)
        {
            activeSlots.Add(peripheral.Slot);

            if (peripheral.IsCharging == true)
            {
                if (peripheral.LevelState is BatteryLevelState.Normal or BatteryLevelState.Full)
                {
                    _notifiedStateBySlot.Remove(peripheral.Slot);
                }

                continue;
            }

            if (peripheral.LevelState is BatteryLevelState.Normal or BatteryLevelState.Full)
            {
                _notifiedStateBySlot.Remove(peripheral.Slot);
                continue;
            }

            bool alreadyNotified = _notifiedStateBySlot.TryGetValue(peripheral.Slot, out BatteryLevelState previousState);

            if (peripheral.LevelState == BatteryLevelState.Low)
            {
                if (alreadyNotified && previousState is BatteryLevelState.Low or BatteryLevelState.Critical)
                {
                    continue;
                }

                _notifiedStateBySlot[peripheral.Slot] = BatteryLevelState.Low;
                notifications.Add(BuildNotification(peripheral, BatteryLevelState.Low));
            }
            else if (peripheral.LevelState == BatteryLevelState.Critical)
            {
                if (alreadyNotified && previousState == BatteryLevelState.Critical)
                {
                    continue;
                }

                _notifiedStateBySlot[peripheral.Slot] = BatteryLevelState.Critical;
                notifications.Add(BuildNotification(peripheral, BatteryLevelState.Critical));
            }
        }

        // Remove estado de slots que não estão mais conectados/vinculados
        foreach (PeripheralSlotType trackedSlot in _notifiedStateBySlot.Keys.ToArray())
        {
            if (!activeSlots.Contains(trackedSlot))
            {
                _notifiedStateBySlot.Remove(trackedSlot);
            }
        }

        return notifications;
    }

    public void Reset() => _notifiedStateBySlot.Clear();

    private static BatteryNotification BuildNotification(ActiveTrayPeripheral peripheral, BatteryLevelState severity)
    {
        string slotLabel = peripheral.Slot switch
        {
            PeripheralSlotType.Mouse => "Mouse",
            PeripheralSlotType.Keyboard => "Teclado",
            PeripheralSlotType.Headset => "Headset",
            _ => throw new ArgumentOutOfRangeException(nameof(peripheral), peripheral.Slot, "Categoria inválida.")
        };

        string title = severity == BatteryLevelState.Critical
            ? $"{slotLabel} bateria crítica"
            : $"{slotLabel} bateria baixa";

        string message = peripheral.DisplayName is not null
            ? $"{peripheral.DisplayName} — Bateria atual: {peripheral.Percentage}"
            : $"Bateria atual: {peripheral.Percentage}";

        return new BatteryNotification(
            Slot: peripheral.Slot,
            Title: title,
            Message: message,
            Percentage: peripheral.Percentage,
            Severity: severity);
    }
}
