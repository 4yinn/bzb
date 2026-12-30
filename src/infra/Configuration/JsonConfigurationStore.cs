using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bzb.Application.Configuration;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;

namespace Bzb.Infra.Configuration;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppConfiguration))]
internal sealed partial class AppConfigurationJsonContext : JsonSerializerContext;

internal sealed class JsonConfigurationStore : IConfigurationStore
{
    private readonly IAppPathResolver _pathResolver;
    private readonly IErrorLogWriter _errorLogWriter;
    private readonly TimeProvider _timeProvider;

    public JsonConfigurationStore(
        IAppPathResolver pathResolver,
        IErrorLogWriter errorLogWriter,
        TimeProvider timeProvider)
    {
        _pathResolver = pathResolver ?? throw new ArgumentNullException(nameof(pathResolver));
        _errorLogWriter = errorLogWriter ?? throw new ArgumentNullException(nameof(errorLogWriter));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<AppConfiguration> LoadAsync(CancellationToken cancellationToken)
    {
        string settingsPath = _pathResolver.ResolveSettingsFilePath();

        if (!File.Exists(settingsPath))
        {
            AppConfiguration initial = AppConfigurationDefaults.CreateInitial();
            await SaveAsync(initial, cancellationToken).ConfigureAwait(false);
            return initial;
        }

        AppConfiguration? loaded;
        try
        {
            string json = await File.ReadAllTextAsync(settingsPath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

            int? fileSchemaVersion = ReadSchemaVersion(json);
            if (fileSchemaVersion != AppConfigurationDefaults.CurrentSchemaVersion)
            {
                AppConfiguration fresh = AppConfigurationDefaults.CreateInitial();
                await SaveAsync(fresh, cancellationToken).ConfigureAwait(false);
                return fresh;
            }

            loaded = JsonSerializer.Deserialize(json, AppConfigurationJsonContext.Default.AppConfiguration);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            await LogConfigurationErrorAsync(
                $"Falha ao ler ou interpretar o arquivo de configuração '{settingsPath}': {ex.Message}",
                ex,
                cancellationToken).ConfigureAwait(false);

            throw new InvalidConfigurationException(
                $"O arquivo de configuração '{settingsPath}' está inválido ou inacessível.",
                [ex.Message],
                ex);
        }

        if (loaded is null)
        {
            const string message = "O arquivo de configuração retornou conteúdo nulo.";
            await LogConfigurationErrorAsync(message, null, cancellationToken).ConfigureAwait(false);
            throw new InvalidConfigurationException(message, [message]);
        }

        ConfigurationValidationResult validation = AppConfigurationValidator.Validate(loaded);
        if (!validation.IsValid)
        {
            string joined = string.Join(" | ", validation.Errors);
            await LogConfigurationErrorAsync(
                $"Configuração inválida em '{settingsPath}': {joined}",
                null,
                cancellationToken).ConfigureAwait(false);

            throw new InvalidConfigurationException(
                $"Configuração inválida em '{settingsPath}'.",
                validation.Errors);
        }

        return loaded;
    }

    public async Task SaveAsync(AppConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        ConfigurationValidationResult validation = AppConfigurationValidator.Validate(configuration);
        if (!validation.IsValid)
        {
            throw new InvalidConfigurationException(
                "Não é possível salvar uma configuração inválida.",
                validation.Errors);
        }

        string settingsPath = _pathResolver.ResolveSettingsFilePath();
        string? directory = Path.GetDirectoryName(settingsPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(configuration, AppConfigurationJsonContext.Default.AppConfiguration);
        await File.WriteAllTextAsync(settingsPath, json, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
    }

    private static int? ReadSchemaVersion(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
            doc.RootElement.TryGetProperty("schemaVersion", out JsonElement versionElement) &&
            versionElement.ValueKind == JsonValueKind.Number &&
            versionElement.TryGetInt32(out int version))
        {
            return version;
        }

        return null;
    }

    private Task LogConfigurationErrorAsync(string message, Exception? exception, CancellationToken cancellationToken) =>
        _errorLogWriter.WriteAsync(
            new ErrorLogEntry(
                OccurredAt: _timeProvider.GetUtcNow(),
                Source: nameof(JsonConfigurationStore),
                Operation: nameof(LoadAsync),
                Message: message,
                DeviceContext: null,
                ExceptionType: exception?.GetType().FullName,
                StackTrace: exception?.StackTrace),
            cancellationToken);
}
