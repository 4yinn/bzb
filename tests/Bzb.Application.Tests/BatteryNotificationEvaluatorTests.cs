using Bzb.Application.Bindings;
using Bzb.Application.Notifications;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;
using Xunit;

namespace Bzb.Application.Tests;

public sealed class BatteryNotificationEvaluatorTests
{
    [Theory]
    [InlineData(PeripheralSlotType.Mouse, "Mouse bateria baixa")]
    [InlineData(PeripheralSlotType.Keyboard, "Teclado bateria baixa")]
    [InlineData(PeripheralSlotType.Headset, "Headset bateria baixa")]
    public void Evaluate_WhenLowBattery_EmitsSlotSpecificTitleAndCurrentPercentage(
        PeripheralSlotType slot,
        string expectedTitle)
    {
        BatteryNotificationEvaluator evaluator = new();
        ActiveTrayPeripheral peripheral = CreateActive(slot, "Device X", 18, BatteryLevelState.Low, isCharging: false);

        IReadOnlyList<BatteryNotification> notifications = evaluator.Evaluate([peripheral]);

        BatteryNotification notification = Assert.Single(notifications);
        Assert.Equal(expectedTitle, notification.Title);
        Assert.Contains("18%", notification.Message, StringComparison.Ordinal);
        Assert.Equal(BatteryLevelState.Low, notification.Severity);
    }

    [Fact]
    public void Evaluate_ConsecutiveLowScans_DoesNotSpam()
    {
        BatteryNotificationEvaluator evaluator = new();

        IReadOnlyList<BatteryNotification> first = evaluator.Evaluate([CreateActive(PeripheralSlotType.Mouse, "ATK", 20, BatteryLevelState.Low)]);
        IReadOnlyList<BatteryNotification> second = evaluator.Evaluate([CreateActive(PeripheralSlotType.Mouse, "ATK", 18, BatteryLevelState.Low)]);
        IReadOnlyList<BatteryNotification> third = evaluator.Evaluate([CreateActive(PeripheralSlotType.Mouse, "ATK", 15, BatteryLevelState.Low)]);

        Assert.Single(first);
        Assert.Empty(second);
        Assert.Empty(third);
    }

    [Fact]
    public void Evaluate_LowToCritical_EscalatesOnce()
    {
        BatteryNotificationEvaluator evaluator = new();

        IReadOnlyList<BatteryNotification> low = evaluator.Evaluate([CreateActive(PeripheralSlotType.Headset, "Cloud", 18, BatteryLevelState.Low)]);
        IReadOnlyList<BatteryNotification> critical1 = evaluator.Evaluate([CreateActive(PeripheralSlotType.Headset, "Cloud", 9, BatteryLevelState.Critical)]);
        IReadOnlyList<BatteryNotification> critical2 = evaluator.Evaluate([CreateActive(PeripheralSlotType.Headset, "Cloud", 8, BatteryLevelState.Critical)]);

        Assert.Equal("Headset bateria baixa", Assert.Single(low).Title);
        Assert.Equal("Headset bateria crítica", Assert.Single(critical1).Title);
        Assert.Empty(critical2);
    }

    [Fact]
    public void Evaluate_AfterRechargingToNormal_ResetsAndNotifiesAgainOnNextDrain()
    {
        BatteryNotificationEvaluator evaluator = new();

        Assert.Single(evaluator.Evaluate([CreateActive(PeripheralSlotType.Mouse, "ATK", 18, BatteryLevelState.Low)]));
        Assert.Empty(evaluator.Evaluate([CreateActive(PeripheralSlotType.Mouse, "ATK", 70, BatteryLevelState.Normal)]));
        Assert.Single(evaluator.Evaluate([CreateActive(PeripheralSlotType.Mouse, "ATK", 19, BatteryLevelState.Low)]));
    }

    [Fact]
    public void Evaluate_WhenCharging_SuppressesNotification()
    {
        BatteryNotificationEvaluator evaluator = new();

        IReadOnlyList<BatteryNotification> result = evaluator.Evaluate([
            CreateActive(PeripheralSlotType.Mouse, "ATK", 10, BatteryLevelState.Critical, isCharging: true)
        ]);

        Assert.Empty(result);
    }

    [Fact]
    public async Task Coordinator_WhenSenderThrows_LogsErrorWithoutThrowing()
    {
        BatteryNotificationEvaluator evaluator = new();
        FailingSender sender = new();
        FakeErrorLogWriter logWriter = new();
        BatteryNotificationCoordinator coordinator = new(evaluator, sender, logWriter, TimeProvider.System);

        await coordinator.ProcessAsync(
            [CreateActive(PeripheralSlotType.Keyboard, "Keychron", 15, BatteryLevelState.Low)],
            CancellationToken.None);

        Assert.Single(logWriter.Entries);
        Assert.Equal(nameof(BatteryNotificationCoordinator), logWriter.Entries[0].Source);
    }

    private static ActiveTrayPeripheral CreateActive(
        PeripheralSlotType slot,
        string? name,
        int percent,
        BatteryLevelState state,
        bool? isCharging = null) =>
        new(slot, PeripheralId.Create($"{slot}-1"), name, BatteryPercentage.Create(percent), state, isCharging);

    private sealed class FailingSender : IBatteryNotificationSender
    {
        public Task SendAsync(BatteryNotification notification, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Falha simulada no Toast.");
    }

    private sealed class FakeErrorLogWriter : IErrorLogWriter
    {
        public List<ErrorLogEntry> Entries { get; } = [];

        public Task WriteAsync(ErrorLogEntry entry, CancellationToken cancellationToken)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
