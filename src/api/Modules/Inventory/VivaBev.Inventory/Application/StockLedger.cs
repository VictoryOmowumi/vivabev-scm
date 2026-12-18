using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using VivaBev.Inventory.Domain;
using VivaBev.Inventory.Infrastructure;
using VivaBev.SharedKernel.Errors;

namespace VivaBev.Inventory.Application;

/// <summary>One item's balance at one site, from its movements.</summary>
public sealed record StockBalance(Guid SiteId, Guid ItemId, string ItemCode, string Description, string UomCode,
    decimal OnHand, decimal AverageCost, DateTime LastMovementAt);

/// <summary>
/// Reads stock on hand from the movement ledger. Average cost is the weighted cost of everything that came in
/// (receipts and count gains); issues and losses go out at that average.
/// </summary>
internal sealed class StockLedger(InventoryDbContext db)
{
    public async Task<List<StockBalance>> BalancesAsync(Guid? siteId, IReadOnlyCollection<Guid>? itemIds, CancellationToken ct)
    {
        var query = db.StockMovements.AsNoTracking();
        if (siteId is not null)
            query = query.Where(m => m.SiteId == siteId);
        if (itemIds is not null)
            query = query.Where(m => itemIds.Contains(m.ItemId));

        // Grouped in memory: movements are few per item, and this keeps the query simple to translate
        var movements = await query.ToListAsync(ct);
        return movements
            .GroupBy(m => new { m.SiteId, m.ItemId })
            .Select(g =>
            {
                var latest = g.OrderByDescending(m => m.OccurredAt).First();
                var inQty = g.Where(m => m.Quantity > 0).Sum(m => m.Quantity);
                var inValue = g.Where(m => m.Quantity > 0).Sum(m => m.Quantity * m.UnitCost);
                return new StockBalance(g.Key.SiteId, g.Key.ItemId, latest.ItemCode, latest.Description, latest.UomCode,
                    g.Sum(m => m.Quantity), inQty == 0 ? 0 : decimal.Round(inValue / inQty, 2), latest.OccurredAt);
            })
            .ToList();
    }

    /// <summary>Balances at one site keyed by item.</summary>
    public async Task<Dictionary<Guid, StockBalance>> AtSiteAsync(Guid siteId, IReadOnlyCollection<Guid>? itemIds, CancellationToken ct) =>
        (await BalancesAsync(siteId, itemIds, ct)).ToDictionary(b => b.ItemId);

    /// <summary>
    /// Runs <paramref name="work"/> while holding the given items at the site, so nobody else can issue them or post a
    /// count for them until it's saved. Without this, two people taking the last units at the same moment could both
    /// pass the on-hand check and leave stock below zero. Locks are taken in item order, so two callers can't deadlock.
    /// </summary>
    public async Task RunLockedAsync(Guid siteId, IEnumerable<Guid> itemIds, Func<Task> work, CancellationToken ct)
    {
        // Join the transaction we're already in (a cross-module one, say), or start our own
        var own = db.Database.CurrentTransaction is null && System.Transactions.Transaction.Current is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            foreach (var itemId in itemIds.Distinct().Order())
                await LockAsync($"stock:{siteId}:{itemId}", ct);

            await work();

            if (own is not null)
                await own.CommitAsync(ct);
        }
        finally
        {
            if (own is not null)
                await own.DisposeAsync();
        }
    }

    private async Task LockAsync(string resource, CancellationToken ct)
    {
        try
        {
            // Held until the transaction ends; waits up to 10 seconds for anyone already holding it
            await db.Database.ExecuteSqlAsync($"""
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 50001, 'stock lock not granted', 1;
                """, ct);
        }
        catch (SqlException e) when (e.Number == 50001)
        {
            throw new ConflictException("Someone else is moving this stock right now. Try again in a moment.");
        }
    }
}
