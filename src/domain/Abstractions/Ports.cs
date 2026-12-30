using Bzb.Domain.Models;

namespace Bzb.Domain.Abstractions;

public interface IPeripheralBatteryProvider
{
    ConnectionType SupportedConnectionType { get; }
    string ProviderName { get; }
    Task<IReadOnlyList<BatteryReading>> ReadAllAsync(CancellationToken cancellationToken);
}

public interface IErrorLogWriter
{
    Task WriteAsync(ErrorLogEntry entry, CancellationToken cancellationToken);
}

public interface IAppPathResolver
{
    string ResolveLogDirectory(string? customDirectory);
    string ResolveSettingsFilePath();
}

public interface IAutoStartService
{
    bool IsEnabled();
    void SetEnabled(bool enabled);
}

public interface IBatteryNotificationSender
{
    Task SendAsync(BatteryNotification notification, CancellationToken cancellationToken);
}
