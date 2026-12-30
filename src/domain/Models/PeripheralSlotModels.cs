namespace Bzb.Domain.Models;

public enum PeripheralSlotType
{
    Mouse = 1,
    Keyboard = 2,
    Headset = 3
}

public enum DeviceColorPreset
{
    White = 1,
    Blue = 2,
    Emerald = 3,
    Amber = 4,
    Rose = 5,
    Violet = 6,
    Cyan = 7,
    Slate = 8
}

public sealed record PeripheralSlotBinding(
    PeripheralSlotType Slot,
    string? PeripheralId,
    string? LastKnownName);

public sealed record BatteryNotification(
    PeripheralSlotType Slot,
    string Title,
    string Message,
    BatteryPercentage Percentage,
    BatteryLevelState Severity);
