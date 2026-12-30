using Bzb.Application.Bindings;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;

namespace Bzb.Application.Notifications;

public interface IBatteryNotificationCoordinator
{
    Task ProcessAsync(IReadOnlyList<ActiveTrayPeripheral> activePeripherals, CancellationToken cancellationToken);
    void Reset();
}

public sealed class BatteryNotificationCoordinator : IBatteryNotificationCoordinator
{
    private readonly BatteryNotificationEvaluator _evaluator;
    private readonly IBatteryNotificationSender _sender;
    private readonly IErrorLogWriter _errorLogWriter;
    private readonly TimeProvider _timeProvider;

    public BatteryNotificationCoordinator(
        BatteryNotificationEvaluator evaluator,
        IBatteryNotificationSender sender,
        IErrorLogWriter errorLogWriter,
        TimeProvider timeProvider)
    {
        _evaluator = evaluator ?? throw new ArgumentNullException(nameof(evaluator));
        _sender = sender ?? throw new ArgumentNullException(nameof(sender));
        _errorLogWriter = errorLogWriter ?? throw new ArgumentNullException(nameof(errorLogWriter));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task ProcessAsync(IReadOnlyList<ActiveTrayPeripheral> activePeripherals, CancellationToken cancellationToken)
    {
        IReadOnlyList<BatteryNotification> notifications = _evaluator.Evaluate(activePeripherals);
        if (notifications.Count == 0)
        {
            return;
        }

        foreach (BatteryNotification notification in notifications)
        {
            try
            {
                await _sender.SendAsync(notification, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                await TryLogErrorAsync(notification, ex, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public void Reset() => _evaluator.Reset();

    private async Task TryLogErrorAsync(BatteryNotification notification, Exception ex, CancellationToken cancellationToken)
    {
        try
        {
            await _errorLogWriter.WriteAsync(
                new ErrorLogEntry(
                    OccurredAt: _timeProvider.GetUtcNow(),
                    Source: nameof(BatteryNotificationCoordinator),
                    Operation: "SendBatteryNotification",
                    Message: ex.Message,
                    DeviceContext: $"{notification.Slot} ({notification.Percentage})",
                    ExceptionType: ex.GetType().FullName,
                    StackTrace: ex.StackTrace),
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Não interrompe o monitoramento caso o log esteja indisponível.
        }
    }
}
