using Bzb.Application.Configuration;

namespace Bzb.Application.Monitoring;

public interface IBatteryPollingScheduler : IAsyncDisposable
{
    event EventHandler<BatteryScanResult>? ScanCompleted;
    bool IsRunning { get; }
    void Start(bool runImmediately = true);
    void UpdateInterval(int intervalSeconds);
    Task StopAsync();
}

public sealed class BatteryPollingScheduler : IBatteryPollingScheduler
{
    private readonly IBatteryMonitorService _monitorService;
    private readonly PeriodicTimer _timer;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private bool _disposed;

    public event EventHandler<BatteryScanResult>? ScanCompleted;
    public bool IsRunning => _loopTask is not null && !_loopTask.IsCompleted;

    public BatteryPollingScheduler(
        IBatteryMonitorService monitorService,
        AppConfiguration configuration,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(monitorService);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(timeProvider);

        ConfigurationValidationResult validation = AppConfigurationValidator.Validate(configuration);
        if (!validation.IsValid)
        {
            throw new InvalidConfigurationException(
                "Configuração inválida fornecida ao BatteryPollingScheduler.",
                validation.Errors);
        }

        _monitorService = monitorService;
        _timer = new PeriodicTimer(TimeSpan.FromSeconds(configuration.Polling.CheckIntervalSeconds), timeProvider);
    }

    public void Start(bool runImmediately = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsRunning)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        _loopTask = RunLoopAsync(runImmediately, _cts.Token);
    }

    public void UpdateInterval(int intervalSeconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (intervalSeconds < AppConfigurationDefaults.MinimumAllowedCheckIntervalSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(intervalSeconds),
                intervalSeconds,
                $"O intervalo mínimo permitido é de {AppConfigurationDefaults.MinimumAllowedCheckIntervalSeconds} segundos.");
        }

        _timer.Period = TimeSpan.FromSeconds(intervalSeconds);
    }

    public async Task StopAsync()
    {
        if (_cts is null || _loopTask is null)
        {
            return;
        }

        await _cts.CancelAsync().ConfigureAwait(false);

        try
        {
            await _loopTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Encerramento esperado.
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _loopTask = null;
        }
    }

    private async Task RunLoopAsync(bool runImmediately, CancellationToken cancellationToken)
    {
        if (runImmediately)
        {
            await ExecuteTickAsync(cancellationToken).ConfigureAwait(false);
        }

        while (await _timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            await ExecuteTickAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        BatteryScanResult result = await _monitorService.CheckAsync(cancellationToken).ConfigureAwait(false);
        ScanCompleted?.Invoke(this, result);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await StopAsync().ConfigureAwait(false);
        _timer.Dispose();
        _disposed = true;
    }
}
