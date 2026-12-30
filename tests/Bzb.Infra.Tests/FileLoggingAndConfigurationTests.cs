using Bzb.Application.Configuration;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;
using Bzb.Infra.Configuration;
using Bzb.Infra.Logging;
using Xunit;

namespace Bzb.Infra.Tests;

public sealed class FileLoggingAndConfigurationTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "BzbTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task TextFileErrorLogWriter_CreatesReadableTxtFile()
    {
        FixedPathResolver pathResolver = new(_tempRoot);
        LoggingConfiguration logConfig = new(CustomLogDirectory: null, MaxRetentionDays: 14);
        using TextFileErrorLogWriter writer = new(pathResolver, logConfig, TimeProvider.System);

        DateTimeOffset occurredAt = new(2026, 12, 29, 23, 15, 0, TimeSpan.Zero);
        ErrorLogEntry entry = new(
            OccurredAt: occurredAt,
            Source: "BleBatteryProvider",
            Operation: "ReadBattery",
            Message: "Permissão Bluetooth recusada.",
            DeviceContext: "Mouse X (BluetoothLe)",
            ExceptionType: "System.UnauthorizedAccessException",
            StackTrace: "at BleBatteryProvider.Read()");

        await writer.WriteAsync(entry, CancellationToken.None);

        string expectedDate = occurredAt.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string expectedFile = Path.Combine(_tempRoot, "Logs", $"bzb-{expectedDate}.txt");
        Assert.True(File.Exists(expectedFile));

        string content = await File.ReadAllTextAsync(expectedFile);
        Assert.Contains("BleBatteryProvider", content, StringComparison.Ordinal);
        Assert.Contains("Permissão Bluetooth recusada.", content, StringComparison.Ordinal);
        Assert.Contains("Mouse X (BluetoothLe)", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task JsonConfigurationStore_CreatesInitialSettingsAndLoadsRoundTrip()
    {
        FixedPathResolver pathResolver = new(_tempRoot);
        LoggingConfiguration logConfig = new(CustomLogDirectory: null, MaxRetentionDays: 14);
        using TextFileErrorLogWriter logWriter = new(pathResolver, logConfig, TimeProvider.System);
        JsonConfigurationStore store = new(pathResolver, logWriter, TimeProvider.System);

        AppConfiguration initial = await store.LoadAsync(CancellationToken.None);
        AppConfiguration reloaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal(300, initial.Polling.CheckIntervalSeconds);
        Assert.Equal(initial.Polling, reloaded.Polling);
        Assert.Equal(initial.BatteryThresholds, reloaded.BatteryThresholds);
        Assert.Equal(initial.Providers, reloaded.Providers);
        Assert.Equal(initial.Logging, reloaded.Logging);
        Assert.Equal(initial.Startup, reloaded.Startup);
        Assert.Equal(initial.Appearance, reloaded.Appearance);
        Assert.Equal(initial.DeviceBindings, reloaded.DeviceBindings);

        string rawJson = await File.ReadAllTextAsync(pathResolver.ResolveSettingsFilePath());
        Assert.Contains("\"Headset\"", rawJson, StringComparison.Ordinal);
        Assert.Contains("\"White\"", rawJson, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\": 1}")]
    [InlineData("{\"schemaVersion\": 999}")]
    public async Task JsonConfigurationStore_WithDifferentOrMissingSchemaVersion_ReplacesWithFreshInitial(string oldJson)
    {
        FixedPathResolver pathResolver = new(_tempRoot);
        Directory.CreateDirectory(_tempRoot);
        await File.WriteAllTextAsync(pathResolver.ResolveSettingsFilePath(), oldJson);

        LoggingConfiguration logConfig = new(CustomLogDirectory: null, MaxRetentionDays: 14);
        using TextFileErrorLogWriter logWriter = new(pathResolver, logConfig, TimeProvider.System);
        JsonConfigurationStore store = new(pathResolver, logWriter, TimeProvider.System);

        AppConfiguration loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal(AppConfigurationDefaults.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Equal(300, loaded.Polling.CheckIntervalSeconds);
    }

    [Fact]
    public async Task JsonConfigurationStore_WithInvalidJson_LogsToTxtAndThrowsWithoutFallback()
    {
        FixedPathResolver pathResolver = new(_tempRoot);
        Directory.CreateDirectory(_tempRoot);
        await File.WriteAllTextAsync(pathResolver.ResolveSettingsFilePath(), "{ invalid json");

        LoggingConfiguration logConfig = new(CustomLogDirectory: null, MaxRetentionDays: 14);
        using TextFileErrorLogWriter logWriter = new(pathResolver, logConfig, TimeProvider.System);
        JsonConfigurationStore store = new(pathResolver, logWriter, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidConfigurationException>(() => store.LoadAsync(CancellationToken.None));

        string[] logFiles = Directory.GetFiles(Path.Combine(_tempRoot, "Logs"), "*.txt");
        Assert.Single(logFiles);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private sealed class FixedPathResolver(string rootDir) : IAppPathResolver
    {
        public string ResolveLogDirectory(string? customDirectory) =>
            customDirectory ?? Path.Combine(rootDir, "Logs");

        public string ResolveSettingsFilePath() =>
            Path.Combine(rootDir, "settings.json");
    }
}
