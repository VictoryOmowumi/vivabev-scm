using Microsoft.EntityFrameworkCore;
using VivaBev.Inventory.Contracts;
using VivaBev.Inventory.Infrastructure;

namespace VivaBev.Inventory.Application;

internal sealed class ReceiptFacts(InventoryDbContext db) : IReceiptFacts
{
    public async Task<IReadOnlyDictionary<Guid, DateTime>> GetLastReceiptTimesAsync(
        IReadOnlyCollection<Guid> purchaseOrderIds, CancellationToken ct = default)
    {
        var receipts = await db.GoodsReceipts.AsNoTracking()
            .Where(r => purchaseOrderIds.Contains(r.PurchaseOrderId))
            .Select(r => new { r.PurchaseOrderId, r.ReceivedAt })
            .ToListAsync(ct);
        return receipts.GroupBy(r => r.PurchaseOrderId).ToDictionary(g => g.Key, g => g.Max(r => r.ReceivedAt));
    }
}
