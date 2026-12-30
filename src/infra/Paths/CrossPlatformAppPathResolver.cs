using Bzb.Domain.Abstractions;

namespace Bzb.Infra.Paths;

internal interface IOsEnvironment
{
    string? GetMyDocumentsPath();
    string? GetUserProfilePath();
}

internal sealed class SystemOsEnvironment : IOsEnvironment
{
    public string? GetMyDocumentsPath()
    {
        string path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    public string? GetUserProfilePath()
    {
        string path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }
}

internal sealed class CrossPlatformAppPathResolver(IOsEnvironment osEnvironment) : IAppPathResolver
{
    private const string AppFolderName = "bzb";
    private const string LogsFolderName = "Logs";
    private const string SettingsFileName = "settings.json";

    private readonly IOsEnvironment _osEnvironment = osEnvironment ?? throw new ArgumentNullException(nameof(osEnvironment));

    public string ResolveLogDirectory(string? customDirectory)
    {
        if (customDirectory is not null)
        {
            if (string.IsNullOrWhiteSpace(customDirectory))
            {
                throw new ArgumentException("O diretório customizado de logs não pode ser vazio.", nameof(customDirectory));
            }

            return customDirectory.Trim();
        }

        return Path.Combine(ResolveAppBaseDirectory(), LogsFolderName);
    }

    public string ResolveSettingsFilePath() =>
        Path.Combine(ResolveAppBaseDirectory(), SettingsFileName);

    private string ResolveAppBaseDirectory()
    {
        string? documentsPath = _osEnvironment.GetMyDocumentsPath();
        if (!string.IsNullOrWhiteSpace(documentsPath))
        {
            return Path.Combine(documentsPath, AppFolderName);
        }

        string? userProfilePath = _osEnvironment.GetUserProfilePath();
        if (!string.IsNullOrWhiteSpace(userProfilePath))
        {
            return Path.Combine(userProfilePath, AppFolderName);
        }

        throw new InvalidOperationException(
            "Não foi possível localizar um diretório de usuário (Documents ou UserProfile) no sistema operacional.");
    }
}
