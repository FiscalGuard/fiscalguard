using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;

namespace FiscalGuard.Infrastructure.Services;

public sealed class NotificationService(
    FiscalGuardDbContext db) : INotificationService
{
    public async Task CreateForAlertAsync(Alert alert, CancellationToken cancellationToken)
    {
        var recipients = await db.OrganizationUsers
            .AsNoTracking()
            .Where(x => x.OrganizationId == alert.OrganizationId && x.IsActive && x.User!.IsActive)
            .Select(x => x.User!.Email)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var recipient in recipients)
        {
            AddNotification(alert, recipient, NotificationChannel.Internal, NotificationStatus.Sent);
        }

        var emailAlertsEnabled = await db.Subscriptions
            .AsNoTracking()
            .Where(x => x.OrganizationId == alert.OrganizationId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => x.Plan != null && x.Plan.EmailAlerts)
            .FirstOrDefaultAsync(cancellationToken);

        if (!emailAlertsEnabled)
        {
            return;
        }

        foreach (var recipient in recipients)
        {
            AddNotification(alert, recipient, NotificationChannel.Email, NotificationStatus.Pending);
        }
    }

    private Notification AddNotification(
        Alert alert,
        string recipient,
        NotificationChannel channel,
        NotificationStatus status)
    {
        var notification = new Notification
        {
            OrganizationId = alert.OrganizationId,
            AlertId = alert.Id,
            FiscalIssueId = alert.FiscalIssueId,
            Recipient = recipient,
            Channel = channel,
            Content = $"{alert.Title}: {alert.Message}",
            Status = status,
            SentAt = status == NotificationStatus.Sent ? DateTimeOffset.UtcNow : null
        };

        db.Notifications.Add(notification);
        return notification;
    }
}
