using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Quartz;

namespace FiscalGuard.Infrastructure.Jobs;

[DisallowConcurrentExecution]
public sealed class NotificationDeliveryJob(
    FiscalGuardDbContext db,
    IEmailService emailService,
    ILogger<NotificationDeliveryJob> logger) : IJob
{
    private const long LockKey = 748291037;

    public async Task Execute(IJobExecutionContext context)
    {
        await using var distributedLock = await PostgresAdvisoryLock.TryAcquireAsync(
            db,
            LockKey,
            context.CancellationToken);
        if (distributedLock is null)
        {
            logger.LogDebug("Notification delivery is already running on another instance.");
            return;
        }

        var retryBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
        var notifications = await db.Notifications
            .Where(x => x.Channel == NotificationChannel.Email
                && x.Attempts < 5
                && (x.Status == NotificationStatus.Pending
                    || (x.Status == NotificationStatus.Failed && x.UpdatedAt <= retryBefore)))
            .OrderBy(x => x.CreatedAt)
            .Take(50)
            .ToListAsync(context.CancellationToken);

        foreach (var notification in notifications)
        {
            try
            {
                var lineSeparator = notification.Content.IndexOf("\n\n", StringComparison.Ordinal);
                var legacySeparator = notification.Content.IndexOf(": ", StringComparison.Ordinal);
                var separator = lineSeparator >= 0 ? lineSeparator : legacySeparator;
                var subject = separator < 0 ? "Alerta FiscalGuard" : notification.Content[..separator];
                var body = separator < 0 ? notification.Content : notification.Content[(separator + 2)..];
                await emailService.SendAsync(notification.Recipient, subject, body, context.CancellationToken);
                notification.Status = NotificationStatus.Sent;
                notification.SentAt = DateTimeOffset.UtcNow;
                notification.Error = null;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                notification.Status = NotificationStatus.Failed;
                notification.Error = exception.GetType().Name;
                logger.LogWarning(exception, "Notification {NotificationId} could not be delivered.", notification.Id);
            }
            finally
            {
                notification.Attempts++;
            }
        }

        await db.SaveChangesAsync(context.CancellationToken);
    }
}
