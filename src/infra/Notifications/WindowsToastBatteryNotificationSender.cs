using System.Security;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;
#if WINDOWS
using System.Runtime.Versioning;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;
#endif

namespace Bzb.Infra.Notifications;

internal static class WindowsToastXmlBuilder
{
    public static string BuildXml(BatteryNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        string escapedTitle = SecurityElement.Escape(notification.Title) ?? notification.Title;
        string escapedMessage = SecurityElement.Escape(notification.Message) ?? notification.Message;

        return
            "<toast>" +
            "<visual>" +
            "<binding template=\"ToastGeneric\">" +
            $"<text>{escapedTitle}</text>" +
            $"<text>{escapedMessage}</text>" +
            "</binding>" +
            "</visual>" +
            "</toast>";
    }
}

internal sealed class NoOpBatteryNotificationSender : IBatteryNotificationSender
{
    public Task SendAsync(BatteryNotification notification, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

#if WINDOWS
[SupportedOSPlatform("windows10.0.19041.0")]
internal sealed class WindowsToastBatteryNotificationSender : IBatteryNotificationSender
{
    private const string AppUserModelId = "Bzb.App";
    private const string DisplayName = "Bzb";
    private bool _aumidRegistered;

    public Task SendAsync(BatteryNotification notification, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureAppUserModelIdRegistered();

        string xmlContent = WindowsToastXmlBuilder.BuildXml(notification);
        XmlDocument xmlDocument = new();
        xmlDocument.LoadXml(xmlContent);

        ToastNotification toast = new(xmlDocument);
        ToastNotifier notifier = ToastNotificationManager.CreateToastNotifier(AppUserModelId);
        notifier.Show(toast);

        return Task.CompletedTask;
    }

    private void EnsureAppUserModelIdRegistered()
    {
        if (_aumidRegistered)
        {
            return;
        }

        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppUserModelId}");
            key.SetValue("DisplayName", DisplayName, RegistryValueKind.String);
        }
        catch
        {
            // Se o registro estiver restrito por política, tenta exibir o Toast mesmo assim.
        }
        finally
        {
            _aumidRegistered = true;
        }
    }
}
#endif

internal sealed class CrossPlatformBatteryNotificationSender : IBatteryNotificationSender
{
    private readonly IBatteryNotificationSender _inner;

    public CrossPlatformBatteryNotificationSender()
    {
#if WINDOWS
        _inner = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)
            ? new WindowsToastBatteryNotificationSender()
            : new NoOpBatteryNotificationSender();
#else
        _inner = new NoOpBatteryNotificationSender();
#endif
    }

    public Task SendAsync(BatteryNotification notification, CancellationToken cancellationToken) =>
        _inner.SendAsync(notification, cancellationToken);
}
