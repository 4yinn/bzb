namespace Bzb.Domain.Models;

public sealed record PeripheralInfo(
    PeripheralId Id,
    string? Name,
    ConnectionType ConnectionType,
    int? VendorId,
    int? ProductId);

public sealed record BatteryReading(
    PeripheralInfo Peripheral,
    BatteryPercentage? Percentage,
    bool? IsCharging,
    BatteryReadStatus Status,
    DateTimeOffset MeasuredAt,
    string? ErrorSummary)
{
    public static BatteryReading Available(
        PeripheralInfo peripheral,
        BatteryPercentage percentage,
        bool? isCharging,
        DateTimeOffset measuredAt) =>
        new(peripheral, percentage, isCharging, BatteryReadStatus.Available, measuredAt, ErrorSummary: null);

    public static BatteryReading Unsupported(
        PeripheralInfo peripheral,
        DateTimeOffset measuredAt) =>
        new(peripheral, Percentage: null, IsCharging: null, BatteryReadStatus.Unsupported, measuredAt, ErrorSummary: null);

    public static BatteryReading Disconnected(
        PeripheralInfo peripheral,
        DateTimeOffset measuredAt) =>
        new(peripheral, Percentage: null, IsCharging: null, BatteryReadStatus.Disconnected, measuredAt, ErrorSummary: null);

    public static BatteryReading ReadError(
        PeripheralInfo peripheral,
        DateTimeOffset measuredAt,
        string errorSummary)
    {
        if (string.IsNullOrWhiteSpace(errorSummary))
        {
            throw new ArgumentException("O resumo do erro deve ser informado.", nameof(errorSummary));
        }

        return new(peripheral, Percentage: null, IsCharging: null, BatteryReadStatus.ReadError, measuredAt, errorSummary);
    }
}

public sealed record ErrorLogEntry(
    DateTimeOffset OccurredAt,
    string Source,
    string Operation,
    string Message,
    string? DeviceContext,
    string? ExceptionType,
    string? StackTrace);
