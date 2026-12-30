using Bzb.Domain.Models;

namespace Bzb.Application.Monitoring;

public sealed record ProviderFailure(
    string ProviderName,
    ConnectionType ConnectionType,
    string Message,
    DateTimeOffset OccurredAt);

public sealed record BatteryScanResult(
    IReadOnlyList<BatteryReading> Readings,
    IReadOnlyList<ProviderFailure> Failures,
    DateTimeOffset CheckedAt,
    DateTimeOffset NextAllowedCheckAt,
    bool FromCache);
