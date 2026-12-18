using Microsoft.EntityFrameworkCore;
using VivaBev.Identity.Contracts;
using VivaBev.Inventory.Contracts;
using VivaBev.Inventory.Domain.Stock;
using VivaBev.Inventory.Infrastructure;
using VivaBev.SharedKernel.Security;

namespace VivaBev.Inventory.Application;

internal sealed class InventoryLookup(InventoryDbContext db, StockLedger ledger, IOrganisationQueries organisation)
    : IInventoryLookup
{
    public async Task<IReadOnlyList<StockBrief>> FindStockAsync(Viewer viewer, string? text, string? siteCode, int limit,
        CancellationToken ct = default)
    {
        var warehouse = viewer.Has(Permissions.Inventory.View);
        if (!warehouse && !viewer.Has(Permissions.Inventory.RequestStock))
            return [];

        var balances = await ledger.BalancesAsync(null, null, ct);
        var sites = new Dictionary<Guid, string>();
        foreach (var id in balances.Select(b => b.SiteId).Distinct())
            sites[id] = (await organisation.GetSiteAsync(id, ct))?.Code ?? "?";

        var open = await db.StockRequests.AsNoTracking().Include(r => r.Lines)
            .Where(r => r.Status == StockRequestStatus.AwaitingApproval || r.Status == StockRequestStatus.Open
                        || r.Status == StockRequestStatus.PartiallyIssued)
            .ToListAsync(ct);
        var reserved = open.SelectMany(r => r.Lines.Select(l => (r.SiteId, l.ItemId, l.Outstanding)))
            .GroupBy(x => (x.SiteId, x.ItemId))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Outstanding));

        return balances
            .Where(b => b.OnHand != 0 || warehouse)
            .Where(b => string.IsNullOrWhiteSpace(siteCode) || sites[b.SiteId].Equals(siteCode.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(b => string.IsNullOrWhiteSpace(text) ||
                        b.ItemCode.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        b.Description.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(b => sites[b.SiteId]).ThenBy(b => b.ItemCode)
            .Take(Math.Clamp(limit, 1, 100))
            .Select(b => new StockBrief(sites[b.SiteId], b.ItemCode, b.Description, b.UomCode, b.OnHand,
                reserved.GetValueOrDefault((b.SiteId, b.ItemId)), warehouse ? b.AverageCost : null, b.LastMovementAt))
            .ToList();
    }
}
