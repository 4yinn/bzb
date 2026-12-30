using Bzb.Domain.Models;
using Bzb.Infra.Notifications;
using Xunit;

namespace Bzb.Infra.Tests;

public sealed class WindowsToastXmlBuilderTests
{
    [Fact]
    public void BuildXml_EscapesSpecialCharactersAndIncludesTitleAndMessage()
    {
        BatteryNotification notification = new(
            Slot: PeripheralSlotType.Mouse,
            Title: "Mouse bateria baixa",
            Message: "ATK & VXE <Pro> — Bateria atual: 18%",
            Percentage: BatteryPercentage.Create(18),
            Severity: BatteryLevelState.Low);

        string xml = WindowsToastXmlBuilder.BuildXml(notification);

        Assert.Contains("<text>Mouse bateria baixa</text>", xml, StringComparison.Ordinal);
        Assert.Contains("ATK &amp; VXE &lt;Pro&gt; — Bateria atual: 18%", xml, StringComparison.Ordinal);
    }
}
