using Microsoft.EntityFrameworkCore;
using VivaBev.Procurement.Contracts;
using VivaBev.Procurement.Infrastructure;

namespace VivaBev.Procurement.Application;

internal sealed class ProcurementFacts(ProcurementDbContext db) : IProcurementFacts
{
    public async Task<IReadOnlyList<OrderFact>> GetOrdersIssuedAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var orders = await db.PurchaseOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.IssuedAt != null && o.IssuedAt >= from && o.IssuedAt < to)
            .ToListAsync(ct);

        // Category and estimate come from the requisition line each order line was sourced from
        var requisitionLineIds = orders.SelectMany(o => o.Lines).Select(l => l.RequisitionLineId).Distinct().ToList();
        var requisitionLines = await db.Requisitions.AsNoTracking()
            .SelectMany(r => r.Lines)
            .Where(l => requisitionLineIds.Contains(l.Id))
            .Select(l => new { l.Id, l.CategoryId, l.EstimatedUnitPrice })
            .ToDictionaryAsync(l => l.Id, ct);

        return orders.Select(o => new OrderFact(
                o.Id, o.Number, o.Status.ToString(), o.SupplierId, o.IssuedAt!.Value, o.ExpectedDelivery,
                o.Lines.Select(l =>
                {
                    var source = requisitionLines.GetValueOrDefault(l.RequisitionLineId);
                    return new OrderLineFact(l.CostCentreId, source?.CategoryId ?? Guid.Empty,
                        decimal.Round(l.Quantity * l.UnitPrice, 2),
                        decimal.Round(l.QuantityReceived * l.UnitPrice, 2),
                        decimal.Round(l.Quantity * (source?.EstimatedUnitPrice ?? l.UnitPrice), 2));
                }).ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<RequisitionFact>> GetRequisitionsSubmittedAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var requisitions = await db.Requisitions.AsNoTracking()
            .Where(r => r.SubmittedAt != null && r.SubmittedAt >= from && r.SubmittedAt < to)
            .Select(r => new { r.Id, r.Number, r.Status, r.DepartmentId, r.CostCentreId, r.EstimatedTotal, r.SubmittedAt, r.ApprovedAt })
            .ToListAsync(ct);

        // When each requisition's order went out: the earliest issue among orders carrying its lines
        var ids = requisitions.Select(r => r.Id).ToList();
        var issued = await db.PurchaseOrders.AsNoTracking()
            .Where(o => o.IssuedAt != null)
            .SelectMany(o => o.Lines.Select(l => new { l.RequisitionId, o.IssuedAt }))
            .Where(x => ids.Contains(x.RequisitionId))
            .ToListAsync(ct);
        var orderIssuedAt = issued.GroupBy(x => x.RequisitionId).ToDictionary(g => g.Key, g => g.Min(x => x.IssuedAt));

        return requisitions.Select(r => new RequisitionFact(
                r.Id, r.Number, r.Status.ToString(), r.DepartmentId, r.CostCentreId, r.EstimatedTotal,
                r.SubmittedAt!.Value, r.ApprovedAt, orderIssuedAt.GetValueOrDefault(r.Id)))
            .ToList();
    }
}
