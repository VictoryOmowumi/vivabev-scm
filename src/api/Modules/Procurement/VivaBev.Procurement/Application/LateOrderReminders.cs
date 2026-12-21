using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VivaBev.Notifications;
using VivaBev.Procurement.Domain.PurchaseOrders;
using VivaBev.Procurement.Infrastructure;
using VivaBev.Suppliers.Contracts;

namespace VivaBev.Procurement.Application;

/// <summary>
/// Once an hour, tells each buyer about their purchase orders that are past their expected delivery date with goods
/// still to come. Once per order per expected date: moving the date and missing it again sends a fresh reminder.
/// </summary>
internal sealed class LateOrderReminders(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LateOrderReminders> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(1); // let startup and seeding finish

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(FirstRunDelay, clock, stoppingToken);
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await RemindAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning(e, "Couldn't check for late purchase orders this round");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RemindAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        var suppliers = scope.ServiceProvider.GetRequiredService<ISupplierQueries>();
        var notifier = scope.ServiceProvider.GetRequiredService<INotifier>();

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var late = await db.PurchaseOrders.AsNoTracking()
            .Where(o => (o.Status == PurchaseOrderStatus.Issued || o.Status == PurchaseOrderStatus.PartiallyReceived)
                        && o.ExpectedDelivery < today)
            .Select(o => new { o.Id, o.Number, o.BuyerId, o.SupplierId, o.ExpectedDelivery, o.Status })
            .ToListAsync(ct);
        if (late.Count == 0)
            return;

        var names = await suppliers.GetNamesAsync(late.Select(o => o.SupplierId).Distinct().ToList(), ct);
        foreach (var order in late)
        {
            var days = today.DayNumber - order.ExpectedDelivery.DayNumber;
            var received = order.Status == PurchaseOrderStatus.PartiallyReceived ? "Part received" : "Nothing received yet";
            await notifier.NotifyAsync(new NotificationRequest(order.BuyerId, NotificationKinds.OrderLate,
                $"{order.Number} is {days} day{(days == 1 ? "" : "s")} late",
                $"{names.GetValueOrDefault(order.SupplierId, "The supplier")} was due to deliver on " +
                $"{order.ExpectedDelivery:d MMM yyyy}. {received}.",
                $"/purchase-orders/{order.Id}",
                DedupKey: $"po-late:{order.Id}:{order.ExpectedDelivery:yyyy-MM-dd}"), ct);
        }
    }
}
