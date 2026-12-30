using Bzb.Application.Bindings;
using Bzb.Application.Configuration;
using Bzb.Application.Monitoring;
using Bzb.Application.Notifications;
using Bzb.Domain.Abstractions;
using Bzb.Infra.Bluetooth;
using Bzb.Infra.Configuration;
using Bzb.Infra.Dongle;
using Bzb.Infra.Logging;
using Bzb.Infra.Notifications;
using Bzb.Infra.Paths;
using Bzb.Infra.Startup;
using Microsoft.Extensions.DependencyInjection;

namespace Bzb.Infra.DependencyInjection;

public static class BzbServiceCollectionExtensions
{
    public static IServiceCollection AddBzbCore(
        this IServiceCollection services,
        AppConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        ConfigurationValidationResult validation = AppConfigurationValidator.Validate(configuration);
        if (!validation.IsValid)
        {
            throw new InvalidConfigurationException(
                "Configuração inválida fornecida na inicialização do Bzb.",
                validation.Errors);
        }

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(configuration);
        services.AddSingleton(configuration.Logging);

        services.AddSingleton<IOsEnvironment, SystemOsEnvironment>();
        services.AddSingleton<IAppPathResolver, CrossPlatformAppPathResolver>();
        services.AddSingleton<IErrorLogWriter, TextFileErrorLogWriter>();
        services.AddSingleton<IConfigurationStore, JsonConfigurationStore>();
        services.AddSingleton<IAutoStartService, CrossPlatformAutoStartService>();
        services.AddSingleton<IBoundPeripheralProjectionService, BoundPeripheralProjectionService>();
        services.AddSingleton<IBatteryNotificationSender, CrossPlatformBatteryNotificationSender>();
        services.AddSingleton<BatteryNotificationEvaluator>();
        services.AddSingleton<IBatteryNotificationCoordinator, BatteryNotificationCoordinator>();

        services.AddSingleton<IHidBatteryProtocol, StandardHidBatteryProtocol>();
        services.AddSingleton<IHidBatteryProtocol, AtkNearLinkBitMouseProtocol>();
        services.AddSingleton<IHidBatteryProtocol, CompxHidBatteryProtocol>();
        services.AddSingleton<IHidBatteryProtocol, LogitechHidPlusPlusBatteryProtocol>();
        services.AddSingleton<IHidBatteryProtocol, RazerHidBatteryProtocol>();
        services.AddSingleton<IHidBatteryProtocol, CorsairHidBatteryProtocol>();
        services.AddSingleton<IHidBatteryProtocol, SteelSeriesHidBatteryProtocol>();
        services.AddSingleton<IHidBatteryProtocol, HyperXHidBatteryProtocol>();
        services.AddSingleton<IPeripheralBatteryProvider, BleBatteryProvider>();
        services.AddSingleton<IPeripheralBatteryProvider, WindowsBluetoothPnpBatteryProvider>();
        services.AddSingleton<IPeripheralBatteryProvider, HidDongleBatteryProvider>();

        services.AddSingleton<IBatteryMonitorService, BatteryMonitorService>();
        services.AddSingleton<IBatteryPollingScheduler, BatteryPollingScheduler>();

        return services;
    }

    public static async Task<AppConfiguration> LoadInitialConfigurationAsync(CancellationToken cancellationToken)
    {
        SystemOsEnvironment env = new();
        CrossPlatformAppPathResolver pathResolver = new(env);
        AppConfiguration initialDefaults = AppConfigurationDefaults.CreateInitial();

        using TextFileErrorLogWriter bootstrapLogWriter = new(
            pathResolver,
            initialDefaults.Logging,
            TimeProvider.System);

        JsonConfigurationStore store = new(pathResolver, bootstrapLogWriter, TimeProvider.System);
        return await store.LoadAsync(cancellationToken).ConfigureAwait(false);
    }
}
