using Bzb.Application.Configuration;
using Xunit;

namespace Bzb.Application.Tests;

public sealed class AppConfigurationValidatorTests
{
    [Fact]
    public void Validate_InitialConfiguration_IsValid()
    {
        AppConfiguration config = AppConfigurationDefaults.CreateInitial();

        ConfigurationValidationResult result = AppConfigurationValidator.Validate(config);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_CheckIntervalBelowMinimum_ReturnsError()
    {
        AppConfiguration config = AppConfigurationDefaults.CreateInitial() with
        {
            Polling = new PollingConfiguration(
                CheckIntervalSeconds: 15,
                MinimumRefreshCooldownSeconds: 10,
                ProviderTimeoutSeconds: 10)
        };

        ConfigurationValidationResult result = AppConfigurationValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("intervalo de verificação", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_CooldownGreaterThanCheckInterval_ReturnsError()
    {
        AppConfiguration config = AppConfigurationDefaults.CreateInitial() with
        {
            Polling = new PollingConfiguration(
                CheckIntervalSeconds: 60,
                MinimumRefreshCooldownSeconds: 120,
                ProviderTimeoutSeconds: 10)
        };

        ConfigurationValidationResult result = AppConfigurationValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("tempo mínimo entre atualizações", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_CriticalGreaterOrEqualLow_ReturnsError()
    {
        AppConfiguration config = AppConfigurationDefaults.CreateInitial() with
        {
            BatteryThresholds = new BatteryThresholdConfiguration(
                LowBatteryPercent: 20,
                CriticalBatteryPercent: 20)
        };

        ConfigurationValidationResult result = AppConfigurationValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("bateria crítica", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_WhitespaceCustomLogDirectory_ReturnsError()
    {
        AppConfiguration config = AppConfigurationDefaults.CreateInitial() with
        {
            Logging = new LoggingConfiguration(
                CustomLogDirectory: "   ",
                MaxRetentionDays: 7)
        };

        ConfigurationValidationResult result = AppConfigurationValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("diretório personalizado de logs", StringComparison.OrdinalIgnoreCase));
    }
}
