using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using VivaBev.SharedKernel.Abstractions;

namespace VivaBev.Notifications;

public sealed record NotificationDto(
    Guid Id, string Kind, string Title, string? Body, string Link, DateTime CreatedAt, DateTime? ReadAt);

/// <summary>The bell: the newest notifications, and how many are unread.</summary>
public sealed record NotificationFeedDto(int Unread, IReadOnlyList<NotificationDto> Items);

/// <summary>Your own notifications only. Nobody can read or mark anyone else's.</summary>
internal static class NotificationEndpoints
{
    private const int FeedSize = 30;

    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications").WithTags("Notifications").RequireAuthorization();

        group.MapGet("", async (ICurrentUser currentUser, NotificationsDbContext db, CancellationToken ct) =>
        {
            var me = currentUser.UserId!.Value;
            var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == me);

            var unread = await mine.CountAsync(n => n.ReadAt == null, ct);
            var items = await mine.OrderByDescending(n => n.CreatedAt).Take(FeedSize)
                .Select(n => new NotificationDto(n.Id, n.Kind, n.Title, n.Body, n.Link, n.CreatedAt, n.ReadAt))
                .ToListAsync(ct);
            return new NotificationFeedDto(unread, items);
        });

        group.MapPost("/{id:guid}/read", async (Guid id, ICurrentUser currentUser, NotificationsDbContext db,
            TimeProvider clock, CancellationToken ct) =>
        {
            var me = currentUser.UserId!.Value;
            var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.UserId == me, ct);
            if (notification is null)
                return Results.NotFound();

            notification.MarkRead(clock.GetUtcNow().UtcDateTime);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/read-all", async (ICurrentUser currentUser, NotificationsDbContext db, TimeProvider clock,
            CancellationToken ct) =>
        {
            var me = currentUser.UserId!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            await db.Notifications.Where(n => n.UserId == me && n.ReadAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadAt, now), ct);
            return Results.NoContent();
        });
    }
}
