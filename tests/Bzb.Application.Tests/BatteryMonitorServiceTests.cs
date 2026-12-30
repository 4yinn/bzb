using Bzb.Application.Configuration;
using Bzb.Application.Monitoring;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;
using Xunit;

namespace Bzb.Application.Tests;

public sealed class BatteryMonitorServiceTests
{
    [Fact]
    public async Task CheckAsync_WithinCooldown_ReturnsCachedResultWithoutCallingProvidersAgain()
    {
        ManualTimeProvider timeProvider = new(new DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero));
        FakeBatteryProvider bleProvider = new(ConnectionType.BluetoothLe, "BLE", timeProvider);
        FakeErrorLogWriter logWriter = new();
        AppConfiguration config = AppConfigurationDefaults.CreateInitial();

        using BatteryMonitorService service = new([bleProvider], logWriter, config, timeProvider);

        BatteryScanResult first = await service.CheckAsync(CancellationToken.None);
        timeProvider.Advance(TimeSpan.FromSeconds(30));
        BatteryScanResult second = await service.CheckAsync(CancellationToken.None);

        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(1, bleProvider.CallCount);
    }

    [Fact]
    public async Task CheckAsync_AfterCooldownExpires_QueriesProvidersAgain()
    {
        ManualTimeProvider timeProvider = new(new DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero));
        FakeBatteryProvider bleProvider = new(ConnectionType.BluetoothLe, "BLE", timeProvider);
        FakeErrorLogWriter logWriter = new();
        AppConfiguration config = AppConfigurationDefaults.CreateInitial();

        using BatteryMonitorService service = new([bleProvider], logWriter, config, timeProvider);

        BatteryScanResult first = await service.CheckAsync(CancellationToken.None);
        timeProvider.Advance(TimeSpan.FromSeconds(config.Polling.MinimumRefreshCooldownSeconds));
        BatteryScanResult second = await service.CheckAsync(CancellationToken.None);

        Assert.False(first.FromCache);
        Assert.False(second.FromCache);
        Assert.Equal(2, bleProvider.CallCount);
    }

    [Fact]
    public async Task CheckAsync_WhenProviderDisabled_SkipsProvider()
    {
        ManualTimeProvider timeProvider = new(new DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero));
        FakeBatteryProvider bleProvider = new(ConnectionType.BluetoothLe, "BLE", timeProvider);
        FakeBatteryProvider dongleProvider = new(ConnectionType.UsbDongle, "HID", timeProvider);
        FakeErrorLogWriter logWriter = new();
        AppConfiguration config = AppConfigurationDefaults.CreateInitial() with
        {
            Providers = new ProviderConfiguration(EnableBluetoothLe: false, EnableUsbDongle: true)
        };

        using BatteryMonitorService service = new([bleProvider, dongleProvider], logWriter, config, timeProvider);

        BatteryScanResult result = await service.CheckAsync(CancellationToken.None);

        Assert.Equal(0, bleProvider.CallCount);
        Assert.Equal(1, dongleProvider.CallCount);
        Assert.Single(result.Readings);
        Assert.Equal(ConnectionType.UsbDongle, result.Readings[0].Peripheral.ConnectionType);
    }

    [Fact]
    public async Task CheckAsync_WhenOneProviderThrows_LogsErrorAndContinuesWithOtherProviders()
    {
        ManualTimeProvider timeProvider = new(new DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero));
        FakeBatteryProvider failingBle = new(ConnectionType.BluetoothLe, "BLE", timeProvider)
        {
            ExceptionToThrow = new InvalidOperationException("Adaptador Bluetooth desligado.")
        };
        FakeBatteryProvider workingDongle = new(ConnectionType.UsbDongle, "HID", timeProvider);
        FakeErrorLogWriter logWriter = new();
        AppConfiguration config = AppConfigurationDefaults.CreateInitial();

        using BatteryMonitorService service = new([failingBle, workingDongle], logWriter, config, timeProvider);

        BatteryScanResult result = await service.CheckAsync(CancellationToken.None);

        Assert.Single(result.Readings);
        Assert.Single(result.Failures);
        Assert.Single(logWriter.Entries);
        Assert.Equal("BLE", logWriter.Entries[0].Source);
        Assert.Contains("Adaptador Bluetooth desligado.", logWriter.Entries[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PollingScheduler_TriggersOnTimerTicksWithoutBusyWaiting()
    {
        ManualTimeProvider timeProvider = new(new DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero));
        FakeBatteryProvider bleProvider = new(ConnectionType.BluetoothLe, "BLE", timeProvider);
        FakeErrorLogWriter logWriter = new();
        AppConfiguration config = AppConfigurationDefaults.CreateInitial() with
        {
            Polling = new PollingConfiguration(
                CheckIntervalSeconds: 60,
                MinimumRefreshCooldownSeconds: 30,
                ProviderTimeoutSeconds: 5)
        };

        using BatteryMonitorService service = new([bleProvider], logWriter, config, timeProvider);
        await using BatteryPollingScheduler scheduler = new(service, config, timeProvider);

        int receivedCount = 0;
        TaskCompletionSource firstTick = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondTick = new(TaskCreationOptions.RunContinuationsAsynchronously);

        scheduler.ScanCompleted += (_, _) =>
        {
            int count = Interlocked.Increment(ref receivedCount);
            if (count == 1)
            {
                firstTick.TrySetResult();
            }
            else if (count == 2)
            {
                secondTick.TrySetResult();
            }
        };

        scheduler.Start(runImmediately: true);
        await firstTick.Task.WaitAsync(TimeSpan.FromSeconds(2));

        timeProvider.Advance(TimeSpan.FromSeconds(60));
        await secondTick.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await scheduler.StopAsync();

        Assert.Equal(2, bleProvider.CallCount);
        Assert.False(scheduler.IsRunning);
    }

    private sealed class FakeBatteryProvider(
        ConnectionType connectionType,
        string providerName,
        TimeProvider timeProvider) : IPeripheralBatteryProvider
    {
        public ConnectionType SupportedConnectionType { get; } = connectionType;
        public string ProviderName { get; } = providerName;
        public int CallCount { get; private set; }
        public Exception? ExceptionToThrow { get; set; }

        public Task<IReadOnlyList<BatteryReading>> ReadAllAsync(CancellationToken cancellationToken)
        {
            CallCount++;

            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            PeripheralInfo peripheral = new(
                PeripheralId.Create($"{ProviderName}-1"),
                Name: $"{ProviderName} Device",
                ConnectionType: SupportedConnectionType,
                VendorId: null,
                ProductId: null);

            BatteryReading reading = BatteryReading.Available(
                peripheral,
                BatteryPercentage.Create(85),
                isCharging: null,
                measuredAt: timeProvider.GetUtcNow());

            return Task.FromResult<IReadOnlyList<BatteryReading>>([reading]);
        }
    }

    private sealed class FakeErrorLogWriter : IErrorLogWriter
    {
        public List<ErrorLogEntry> Entries { get; } = [];

        public Task WriteAsync(ErrorLogEntry entry, CancellationToken cancellationToken)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = startUtc;
        private readonly List<ManualTimer> _timers = [];

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta)
        {
            _utcNow = _utcNow.Add(delta);

            foreach (ManualTimer timer in _timers.ToArray())
            {
                timer.CheckAndFire(_utcNow);
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            ManualTimer timer = new(callback, state, _utcNow, dueTime, period);
            _timers.Add(timer);
            return timer;
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private DateTimeOffset? _nextFireUtc;
            private TimeSpan _period;
            private bool _disposed;

            public ManualTimer(TimerCallback callback, object? state, DateTimeOffset now, TimeSpan dueTime, TimeSpan period)
            {
                _callback = callback;
                _state = state;
                _period = period;
                _nextFireUtc = dueTime == Timeout.InfiniteTimeSpan ? null : now.Add(dueTime);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (_disposed)
                {
                    return false;
                }

                _period = period;
                _nextFireUtc = dueTime == Timeout.InfiniteTimeSpan ? null : DateTimeOffset.MinValue;
                return true;
            }

            public void CheckAndFire(DateTimeOffset now)
            {
                if (_disposed || _nextFireUtc is null || now < _nextFireUtc.Value)
                {
                    return;
                }

                _nextFireUtc = _period == Timeout.InfiniteTimeSpan || _period <= TimeSpan.Zero
                    ? null
                    : now.Add(_period);

                _callback(_state);
            }

            public void Dispose() => _disposed = true;

            public ValueTask DisposeAsync()
            {
                _disposed = true;
                return ValueTask.CompletedTask;
            }
        }
    }
}
