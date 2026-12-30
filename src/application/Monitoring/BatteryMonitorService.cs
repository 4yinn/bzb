using Bzb.Application.Configuration;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;

namespace Bzb.Application.Monitoring;

public interface IBatteryMonitorService : IDisposable
{
    BatteryScanResult? LastResult { get; }
    Task<BatteryScanResult> CheckAsync(CancellationToken cancellationToken);
}

public sealed class BatteryMonitorService : IBatteryMonitorService
{
    private readonly IReadOnlyList<IPeripheralBatteryProvider> _providers;
    private readonly IErrorLogWriter _errorLogWriter;
    private readonly AppConfiguration _configuration;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private BatteryScanResult? _lastResult;
    private bool _disposed;

    public BatteryScanResult? LastResult => _lastResult;

    public BatteryMonitorService(
        IEnumerable<IPeripheralBatteryProvider> providers,
        IErrorLogWriter errorLogWriter,
        AppConfiguration configuration,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(errorLogWriter);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(timeProvider);

        ConfigurationValidationResult validation = AppConfigurationValidator.Validate(configuration);
        if (!validation.IsValid)
        {
            throw new InvalidConfigurationException(
                "Configuração inválida fornecida ao BatteryMonitorService.",
                validation.Errors);
        }

        _providers = providers.ToArray();
        _errorLogWriter = errorLogWriter;
        _configuration = configuration;
        _timeProvider = timeProvider;
    }

    public async Task<BatteryScanResult> CheckAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();

            if (_lastResult is not null && now < _lastResult.NextAllowedCheckAt)
            {
                return _lastResult with { FromCache = true };
            }

            List<BatteryReading> readings = [];
            List<ProviderFailure> failures = [];

            TimeSpan providerTimeout = TimeSpan.FromSeconds(_configuration.Polling.ProviderTimeoutSeconds);

            foreach (IPeripheralBatteryProvider provider in _providers)
            {
                if (!IsProviderEnabled(provider.SupportedConnectionType))
                {
                    continue;
                }

                await ExecuteProviderAsync(provider, providerTimeout, readings, failures, cancellationToken)
                    .ConfigureAwait(false);
            }

            DateTimeOffset completedAt = _timeProvider.GetUtcNow();
            DateTimeOffset nextAllowed = completedAt.AddSeconds(_configuration.Polling.MinimumRefreshCooldownSeconds);

            BatteryScanResult result = new(
                Readings: readings,
                Failures: failures,
                CheckedAt: completedAt,
                NextAllowedCheckAt: nextAllowed,
                FromCache: false);

            _lastResult = result;
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsProviderEnabled(ConnectionType connectionType) =>
        connectionType switch
        {
            ConnectionType.BluetoothLe => _configuration.Providers.EnableBluetoothLe,
            ConnectionType.UsbDongle => _configuration.Providers.EnableUsbDongle,
            _ => false
        };

    private async Task ExecuteProviderAsync(
        IPeripheralBatteryProvider provider,
        TimeSpan providerTimeout,
        List<BatteryReading> readings,
        List<ProviderFailure> failures,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(providerTimeout);

        try
        {
            IReadOnlyList<BatteryReading> providerReadings = await provider
                .ReadAllAsync(timeoutCts.Token)
                .ConfigureAwait(false);

            foreach (BatteryReading reading in providerReadings)
            {
                readings.Add(reading);

                if (reading.Status == BatteryReadStatus.ReadError)
                {
                    await TryWriteErrorLogAsync(
                        new ErrorLogEntry(
                            OccurredAt: reading.MeasuredAt,
                            Source: provider.ProviderName,
                            Operation: "ReadPeripheralBattery",
                            Message: reading.ErrorSummary ?? "Falha ao ler bateria do periférico.",
                            DeviceContext: FormatDeviceContext(reading.Peripheral),
                            ExceptionType: null,
                            StackTrace: null),
                        cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            DateTimeOffset failedAt = _timeProvider.GetUtcNow();
            string message = $"Tempo limite ({providerTimeout.TotalSeconds:0}s) excedido ao consultar provedor {provider.ProviderName}.";

            failures.Add(new ProviderFailure(provider.ProviderName, provider.SupportedConnectionType, message, failedAt));

            await TryWriteErrorLogAsync(
                new ErrorLogEntry(
                    OccurredAt: failedAt,
                    Source: provider.ProviderName,
                    Operation: "ReadAllAsync",
                    Message: message,
                    DeviceContext: provider.SupportedConnectionType.ToString(),
                    ExceptionType: ex.GetType().FullName,
                    StackTrace: ex.StackTrace),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DateTimeOffset failedAt = _timeProvider.GetUtcNow();

            failures.Add(new ProviderFailure(provider.ProviderName, provider.SupportedConnectionType, ex.Message, failedAt));

            await TryWriteErrorLogAsync(
                new ErrorLogEntry(
                    OccurredAt: failedAt,
                    Source: provider.ProviderName,
                    Operation: "ReadAllAsync",
                    Message: ex.Message,
                    DeviceContext: provider.SupportedConnectionType.ToString(),
                    ExceptionType: ex.GetType().FullName,
                    StackTrace: ex.StackTrace),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task TryWriteErrorLogAsync(ErrorLogEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            await _errorLogWriter.WriteAsync(entry, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Evita derrubar o ciclo de monitoramento caso o sistema de arquivos esteja temporariamente indisponível.
        }
    }

    private static string FormatDeviceContext(PeripheralInfo peripheral)
    {
        string displayName = peripheral.Name ?? "(sem nome)";
        if (peripheral.VendorId is not null && peripheral.ProductId is not null)
        {
            return $"{displayName} ({peripheral.ConnectionType} | VID:0x{peripheral.VendorId.Value:X4} PID:0x{peripheral.ProductId.Value:X4} | Id:{peripheral.Id})";
        }

        return $"{displayName} ({peripheral.ConnectionType} | Id:{peripheral.Id})";
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _gate.Dispose();
        _disposed = true;
    }
}
