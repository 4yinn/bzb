using Bzb.Infra.Paths;
using Xunit;

namespace Bzb.Infra.Tests;

public sealed class CrossPlatformAppPathResolverTests
{
    [Fact]
    public void ResolveLogDirectory_WithMyDocuments_ReturnsDocumentsSubfolder()
    {
        FakeOsEnvironment env = new(myDocuments: "/home/user/Documents", userProfile: "/home/user");
        CrossPlatformAppPathResolver resolver = new(env);

        string logDir = resolver.ResolveLogDirectory(customDirectory: null);

        Assert.Equal(Path.Combine("/home/user/Documents", "bzb", "Logs"), logDir);
    }

    [Fact]
    public void ResolveLogDirectory_WithoutMyDocuments_UsesUserProfile()
    {
        FakeOsEnvironment env = new(myDocuments: null, userProfile: "/home/headless");
        CrossPlatformAppPathResolver resolver = new(env);

        string logDir = resolver.ResolveLogDirectory(customDirectory: null);

        Assert.Equal(Path.Combine("/home/headless", "bzb", "Logs"), logDir);
    }

    [Fact]
    public void ResolveLogDirectory_WithCustomDirectory_UsesCustomDirectory()
    {
        FakeOsEnvironment env = new(myDocuments: "/home/user/Documents", userProfile: "/home/user");
        CrossPlatformAppPathResolver resolver = new(env);

        string logDir = resolver.ResolveLogDirectory("  /tmp/custom-logs  ");

        Assert.Equal("/tmp/custom-logs", logDir);
    }

    [Fact]
    public void ResolveLogDirectory_WhenNoUserDirectoryExists_ThrowsInvalidOperationException()
    {
        FakeOsEnvironment env = new(myDocuments: null, userProfile: null);
        CrossPlatformAppPathResolver resolver = new(env);

        Assert.Throws<InvalidOperationException>(() => resolver.ResolveLogDirectory(customDirectory: null));
    }

    private sealed class FakeOsEnvironment(string? myDocuments, string? userProfile) : IOsEnvironment
    {
        public string? GetMyDocumentsPath() => myDocuments;
        public string? GetUserProfilePath() => userProfile;
    }
}
