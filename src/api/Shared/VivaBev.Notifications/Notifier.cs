using Microsoft.EntityFrameworkCore;

namespace VivaBev.Notifications;

internal sealed class Notifier(NotificationsDbContext db, TimeProvider clock) : INotifier
{
    public async Task NotifyAsync(NotificationRequest request, CancellationToken ct = default)
    {
        if (request.UserId == Guid.Empty)
            return;
        if (request.DedupKey is { } key &&
            await db.Notifications.AnyAsync(n => n.UserId == request.UserId && n.DedupKey == key, ct))
            return;

        db.Notifications.Add(new Notification(request, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(ct);
    }
}
