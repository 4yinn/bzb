using Bzb.Infra.Startup;
using Xunit;

namespace Bzb.Infra.Tests;

public sealed class AutoStartServicesTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "BzbAutoStartTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void LinuxXdgAutoStartService_EnableAndDisable_ManagesDesktopFile()
    {
        LinuxXdgAutoStartService service = new(_tempDir, () => "/usr/local/bin/Bzb");

        Assert.False(service.IsEnabled());

        service.SetEnabled(true);
        Assert.True(service.IsEnabled());

        string desktopFile = Path.Combine(_tempDir, "bzb.desktop");
        string content = File.ReadAllText(desktopFile);
        Assert.Contains("Exec=\"/usr/local/bin/Bzb\"", content, StringComparison.Ordinal);
        Assert.Contains("X-GNOME-Autostart-enabled=true", content, StringComparison.Ordinal);

        service.SetEnabled(false);
        Assert.False(service.IsEnabled());
        Assert.False(File.Exists(desktopFile));
    }

    [Fact]
    public void MacOsLaunchAgentAutoStartService_EnableAndDisable_ManagesEscapedPlistFile()
    {
        MacOsLaunchAgentAutoStartService service = new(_tempDir, () => "/Applications/Bzb & App.app/Contents/MacOS/Bzb");

        Assert.False(service.IsEnabled());

        service.SetEnabled(true);
        Assert.True(service.IsEnabled());

        string plistFile = Path.Combine(_tempDir, "com.Bzb.app.plist");
        string content = File.ReadAllText(plistFile);
        Assert.Contains("Bzb &amp; App.app", content, StringComparison.Ordinal);
        Assert.Contains("<key>RunAtLoad</key>", content, StringComparison.Ordinal);

        service.SetEnabled(false);
        Assert.False(service.IsEnabled());
        Assert.False(File.Exists(plistFile));
    }

    [Fact]
    public void AutoStartServices_WhenProcessPathIsNull_ThrowExplicitlyWithoutFallback()
    {
        LinuxXdgAutoStartService linux = new(_tempDir, () => null);
        MacOsLaunchAgentAutoStartService mac = new(_tempDir, () => null);

        Assert.Throws<InvalidOperationException>(() => linux.SetEnabled(true));
        Assert.Throws<InvalidOperationException>(() => mac.SetEnabled(true));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
