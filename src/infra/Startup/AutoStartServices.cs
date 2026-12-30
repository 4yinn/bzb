using System.Runtime.Versioning;
using System.Security;
using System.Text;
using Bzb.Domain.Abstractions;
using Microsoft.Win32;

namespace Bzb.Infra.Startup;

internal sealed class LinuxXdgAutoStartService(string autostartDirectory, Func<string?> processPathProvider) : IAutoStartService
{
    private const string DesktopFileName = "bzb.desktop";
    private readonly string _desktopFilePath = Path.Combine(autostartDirectory, DesktopFileName);

    public bool IsEnabled() => File.Exists(_desktopFilePath);

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(_desktopFilePath))
            {
                File.Delete(_desktopFilePath);
            }

            return;
        }

        string processPath = ResolveProcessPath(processPathProvider);
        string? directory = Path.GetDirectoryName(_desktopFilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string escapedExec = processPath.Replace("\"", "\\\"", StringComparison.Ordinal);
        string content =
            "[Desktop Entry]\n" +
            "Type=Application\n" +
            "Version=1.0\n" +
            "Name=Bzb\n" +
            "Comment=Monitor de bateria de periféricos\n" +
            $"Exec=\"{escapedExec}\"\n" +
            "Terminal=false\n" +
            "X-GNOME-Autostart-enabled=true\n";

        File.WriteAllText(_desktopFilePath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    internal static string ResolveDefaultDirectory()
    {
        string? xdgConfigHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdgConfigHome))
        {
            return Path.Combine(xdgConfigHome, "autostart");
        }

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(userProfile))
        {
            throw new InvalidOperationException("Não foi possível localizar o diretório do usuário para configurar o autostart no Linux.");
        }

        return Path.Combine(userProfile, ".config", "autostart");
    }

    private static string ResolveProcessPath(Func<string?> provider)
    {
        string? path = provider();
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidOperationException("Não foi possível determinar o caminho do executável atual para configurar a inicialização automática.");
        }

        return path;
    }
}

internal sealed class MacOsLaunchAgentAutoStartService(string launchAgentsDirectory, Func<string?> processPathProvider) : IAutoStartService
{
    private const string Label = "com.Bzb.app";
    private const string PlistFileName = Label + ".plist";
    private readonly string _plistPath = Path.Combine(launchAgentsDirectory, PlistFileName);

    public bool IsEnabled() => File.Exists(_plistPath);

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(_plistPath))
            {
                File.Delete(_plistPath);
            }

            return;
        }

        string? processPath = processPathProvider();
        if (string.IsNullOrWhiteSpace(processPath))
        {
            throw new InvalidOperationException("Não foi possível determinar o caminho do executável atual para configurar o LaunchAgent no macOS.");
        }

        string? directory = Path.GetDirectoryName(_plistPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string escapedPath = SecurityElement.Escape(processPath) ?? processPath;
        string content =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
            "<plist version=\"1.0\">\n" +
            "<dict>\n" +
            "    <key>Label</key>\n" +
            $"    <string>{Label}</string>\n" +
            "    <key>ProgramArguments</key>\n" +
            "    <array>\n" +
            $"        <string>{escapedPath}</string>\n" +
            "    </array>\n" +
            "    <key>RunAtLoad</key>\n" +
            "    <true/>\n" +
            "    <key>KeepAlive</key>\n" +
            "    <false/>\n" +
            "</dict>\n" +
            "</plist>\n";

        File.WriteAllText(_plistPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    internal static string ResolveDefaultDirectory()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(userProfile))
        {
            throw new InvalidOperationException("Não foi possível localizar o diretório do usuário para configurar o LaunchAgent no macOS.");
        }

        return Path.Combine(userProfile, "Library", "LaunchAgents");
    }
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsRegistryAutoStartService(Func<string?> processPathProvider) : IAutoStartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Bzb";

    public bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        object? value = key?.GetValue(ValueName);
        return value is string text && !string.IsNullOrWhiteSpace(text);
    }

    public void SetEnabled(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException($"Não foi possível abrir a chave de registro '{RunKeyPath}'.");

        if (!enabled)
        {
            if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return;
        }

        string? processPath = processPathProvider();
        if (string.IsNullOrWhiteSpace(processPath))
        {
            throw new InvalidOperationException("Não foi possível determinar o caminho do executável atual para configurar a inicialização no Windows.");
        }

        key.SetValue(ValueName, $"\"{processPath}\"", RegistryValueKind.String);
    }
}

internal sealed class CrossPlatformAutoStartService : IAutoStartService
{
    private readonly IAutoStartService _inner;

    public CrossPlatformAutoStartService()
    {
        if (OperatingSystem.IsWindows())
        {
            _inner = new WindowsRegistryAutoStartService(() => Environment.ProcessPath);
        }
        else if (OperatingSystem.IsMacOS())
        {
            _inner = new MacOsLaunchAgentAutoStartService(
                MacOsLaunchAgentAutoStartService.ResolveDefaultDirectory(),
                () => Environment.ProcessPath);
        }
        else if (OperatingSystem.IsLinux())
        {
            _inner = new LinuxXdgAutoStartService(
                LinuxXdgAutoStartService.ResolveDefaultDirectory(),
                () => Environment.ProcessPath);
        }
        else
        {
            throw new PlatformNotSupportedException("Inicialização automática com o sistema não é suportada nesta plataforma.");
        }
    }

    public bool IsEnabled() => _inner.IsEnabled();
    public void SetEnabled(bool enabled) => _inner.SetEnabled(enabled);
}
