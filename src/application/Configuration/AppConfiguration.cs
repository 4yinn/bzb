using Bzb.Domain.Models;

namespace Bzb.Application.Configuration;

public sealed record AppConfiguration(
    int SchemaVersion,
    PollingConfiguration Polling,
    BatteryThresholdConfiguration BatteryThresholds,
    ProviderConfiguration Providers,
    LoggingConfiguration Logging,
    StartupConfiguration Startup,
    AppearanceConfiguration Appearance,
    IReadOnlyList<PeripheralSlotBinding> DeviceBindings);

public sealed record PollingConfiguration(
    int CheckIntervalSeconds,
    int MinimumRefreshCooldownSeconds,
    int ProviderTimeoutSeconds);

public sealed record BatteryThresholdConfiguration(
    int LowBatteryPercent,
    int CriticalBatteryPercent);

public sealed record ProviderConfiguration(
    bool EnableBluetoothLe,
    bool EnableUsbDongle);

public sealed record LoggingConfiguration(
    string? CustomLogDirectory,
    int MaxRetentionDays);

public sealed record StartupConfiguration(
    bool StartWithSystem);

public sealed record AppearanceConfiguration(
    DeviceColorPreset AccentColor);

public static class AppConfigurationDefaults
{
    public const int CurrentSchemaVersion = 2;
    public const int MinimumAllowedCheckIntervalSeconds = 30;
    public const int MinimumAllowedCooldownSeconds = 10;
    public const int MinimumAllowedProviderTimeoutSeconds = 1;
    public const int MaximumAllowedProviderTimeoutSeconds = 60;

    /// <summary>
    /// Cria o modelo inicial exclusivamente quando o arquivo de configuração ainda não existe
    /// ou quando a versão do arquivo difere de CurrentSchemaVersion.
    /// </summary>
    public static AppConfiguration CreateInitial() =>
        new(
            SchemaVersion: CurrentSchemaVersion,
            Polling: new PollingConfiguration(
                CheckIntervalSeconds: 300,
                MinimumRefreshCooldownSeconds: 60,
                ProviderTimeoutSeconds: 10),
            BatteryThresholds: new BatteryThresholdConfiguration(
                LowBatteryPercent: 20,
                CriticalBatteryPercent: 10),
            Providers: new ProviderConfiguration(
                EnableBluetoothLe: true,
                EnableUsbDongle: true),
            Logging: new LoggingConfiguration(
                CustomLogDirectory: null,
                MaxRetentionDays: 14),
            Startup: new StartupConfiguration(
                StartWithSystem: false),
            Appearance: new AppearanceConfiguration(
                AccentColor: DeviceColorPreset.White),
            DeviceBindings:
            [
                new PeripheralSlotBinding(PeripheralSlotType.Mouse, PeripheralId: null, LastKnownName: null),
                new PeripheralSlotBinding(PeripheralSlotType.Keyboard, PeripheralId: null, LastKnownName: null),
                new PeripheralSlotBinding(PeripheralSlotType.Headset, PeripheralId: null, LastKnownName: null)
            ]);
}

public sealed record ConfigurationValidationResult(IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

public sealed class InvalidConfigurationException : Exception
{
    public IReadOnlyList<string> ValidationErrors { get; }

    public InvalidConfigurationException(string message, IReadOnlyList<string> validationErrors, Exception? innerException = null)
        : base(message, innerException)
    {
        ValidationErrors = validationErrors;
    }
}

public static class AppConfigurationValidator
{
    public static ConfigurationValidationResult Validate(AppConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        List<string> errors = [];

        if (configuration.SchemaVersion != AppConfigurationDefaults.CurrentSchemaVersion)
        {
            errors.Add($"A versão da configuração deve ser {AppConfigurationDefaults.CurrentSchemaVersion}.");
        }

        if (configuration.Polling is null)
        {
            errors.Add("As configurações de atualização são obrigatórias.");
        }
        else
        {
            if (configuration.Polling.CheckIntervalSeconds < AppConfigurationDefaults.MinimumAllowedCheckIntervalSeconds)
            {
                errors.Add($"O intervalo de verificação deve ser de no mínimo {AppConfigurationDefaults.MinimumAllowedCheckIntervalSeconds} segundos.");
            }

            if (configuration.Polling.MinimumRefreshCooldownSeconds < AppConfigurationDefaults.MinimumAllowedCooldownSeconds)
            {
                errors.Add($"O tempo mínimo entre atualizações deve ser de no mínimo {AppConfigurationDefaults.MinimumAllowedCooldownSeconds} segundos.");
            }

            if (configuration.Polling.MinimumRefreshCooldownSeconds > configuration.Polling.CheckIntervalSeconds)
            {
                errors.Add("O tempo mínimo entre atualizações não pode ser maior que o intervalo de verificação.");
            }

            if (configuration.Polling.ProviderTimeoutSeconds < AppConfigurationDefaults.MinimumAllowedProviderTimeoutSeconds ||
                configuration.Polling.ProviderTimeoutSeconds > AppConfigurationDefaults.MaximumAllowedProviderTimeoutSeconds)
            {
                errors.Add($"O tempo limite dos provedores deve estar entre {AppConfigurationDefaults.MinimumAllowedProviderTimeoutSeconds} e {AppConfigurationDefaults.MaximumAllowedProviderTimeoutSeconds} segundos.");
            }
        }

        if (configuration.BatteryThresholds is null)
        {
            errors.Add("Os limites de bateria são obrigatórios.");
        }
        else
        {
            if (configuration.BatteryThresholds.CriticalBatteryPercent is < 1 or > 100)
            {
                errors.Add("O percentual de bateria crítica deve estar entre 1% e 100%.");
            }

            if (configuration.BatteryThresholds.LowBatteryPercent is < 1 or > 100)
            {
                errors.Add("O percentual de bateria baixa deve estar entre 1% e 100%.");
            }

            if (configuration.BatteryThresholds.CriticalBatteryPercent >= configuration.BatteryThresholds.LowBatteryPercent)
            {
                errors.Add("O percentual de bateria crítica deve ser menor que o de bateria baixa.");
            }
        }

        if (configuration.Providers is null)
        {
            errors.Add("As configurações de provedores são obrigatórias.");
        }

        if (configuration.Logging is null)
        {
            errors.Add("As configurações de log são obrigatórias.");
        }
        else
        {
            if (configuration.Logging.MaxRetentionDays < 1)
            {
                errors.Add("O tempo de retenção de logs deve ser de no mínimo 1 dia.");
            }

            if (configuration.Logging.CustomLogDirectory is not null &&
                string.IsNullOrWhiteSpace(configuration.Logging.CustomLogDirectory))
            {
                errors.Add("O diretório personalizado de logs deve ser um caminho válido ou ficar em branco.");
            }
        }

        if (configuration.Startup is null)
        {
            errors.Add("As configurações de inicialização são obrigatórias.");
        }

        if (configuration.Appearance is null)
        {
            errors.Add("As configurações de aparência são obrigatórias.");
        }
        else if (!Enum.IsDefined(configuration.Appearance.AccentColor))
        {
            errors.Add($"A cor de destaque selecionada é inválida: {configuration.Appearance.AccentColor}.");
        }

        if (configuration.DeviceBindings is null)
        {
            errors.Add("Os vínculos de dispositivos são obrigatórios.");
        }
        else
        {
            HashSet<PeripheralSlotType> seenSlots = [];
            HashSet<string> seenPeripheralIds = new(StringComparer.Ordinal);

            foreach (PeripheralSlotBinding binding in configuration.DeviceBindings)
            {
                if (!Enum.IsDefined(binding.Slot))
                {
                    errors.Add($"Existe uma categoria de dispositivo inválida: {binding.Slot}.");
                }
                else if (!seenSlots.Add(binding.Slot))
                {
                    errors.Add($"A categoria de dispositivo '{binding.Slot}' está duplicada.");
                }

                if (binding.PeripheralId is not null)
                {
                    if (string.IsNullOrWhiteSpace(binding.PeripheralId))
                    {
                        errors.Add($"O dispositivo vinculado à categoria '{binding.Slot}' possui um identificador inválido.");
                    }
                    else if (!seenPeripheralIds.Add(binding.PeripheralId.Trim()))
                    {
                        errors.Add($"O periférico '{binding.PeripheralId}' está vinculado a mais de uma categoria.");
                    }
                }
            }
        }

        return new ConfigurationValidationResult(errors);
    }
}

public interface IConfigurationStore
{
    Task<AppConfiguration> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(AppConfiguration configuration, CancellationToken cancellationToken);
}
