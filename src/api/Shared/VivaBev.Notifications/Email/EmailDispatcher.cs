using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VivaBev.Identity.Contracts;

namespace VivaBev.Notifications.Email;

/// <summary>
/// Sends notification emails from the outbox (notifications waiting for email), a few at a time, in the background.
/// The request that raised a notification never waits on a mail server, and an email is only sent for a
/// notification that was actually saved. A failed send is retried on the next round, up to three times.
/// </summary>
internal sealed class EmailDispatcher(
    IServiceScopeFactory scopes, IOptions<EmailOptions> options, TimeProvider clock, ILogger<EmailDispatcher> logger)
    : BackgroundService
{
    private const int BatchSize = 25;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, options.Value.PollSeconds));
        using var timer = new PeriodicTimer(interval, clock);
        do
        {
            try
            {
                await SendPendingAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The database may not be migrated yet, or be briefly unreachable: try again next round
                logger.LogWarning(e, "Couldn't send notification emails this round");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task SendPendingAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<IUserDirectory>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();

        var pending = await db.Notifications
            .Where(n => n.EmailStatus == EmailStatus.Pending)
            .OrderBy(n => n.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(ct);
        if (pending.Count == 0)
            return;

        var people = await users.GetUsersAsync(pending.Select(n => n.UserId).Distinct().ToList(), ct);
        foreach (var notification in pending)
        {
            if (people.GetValueOrDefault(notification.UserId) is not { IsActive: true, Email.Length: > 0 } person)
            {
                notification.EmailNotPossible("No active user with an email address.");
                continue;
            }

            try
            {
                await sender.SendAsync(Compose(notification, person, options.Value.AppBaseUrl), ct);
                notification.EmailSent(clock.GetUtcNow().UtcDateTime);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning(e, "Email for notification {Id} failed", notification.Id);
                notification.EmailFailed(e.Message);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    internal static EmailMessage Compose(Notification notification, UserSummaryDto person, string appBaseUrl)
    {
        var link = appBaseUrl.TrimEnd('/') + notification.Link;
        var body = string.Join("\n\n", new[]
        {
            $"Hi {person.DisplayName.Split(' ')[0]},",
            notification.Title + (notification.Body is null ? "" : "\n" + notification.Body),
            $"Open it in VivaBev SCM:\n{link}",
            "You're getting this because of your role in VivaBev SCM. "
            + $"Sent {notification.CreatedAt.ToString("d MMM yyyy, HH:mm 'UTC'", CultureInfo.InvariantCulture)}.",
        });
        return new EmailMessage(person.Email, person.DisplayName, notification.Title, body);
    }
}
