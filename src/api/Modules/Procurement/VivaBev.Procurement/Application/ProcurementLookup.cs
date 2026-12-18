using Microsoft.EntityFrameworkCore;
using VivaBev.Approvals.Contracts;
using VivaBev.Identity.Contracts;
using VivaBev.Procurement.Contracts;
using VivaBev.Procurement.Domain.PurchaseOrders;
using VivaBev.Procurement.Domain.Requisitions;
using VivaBev.Procurement.Domain.Sourcing;
using VivaBev.Procurement.Infrastructure;
using VivaBev.SharedKernel.Security;
using VivaBev.Suppliers.Contracts;

namespace VivaBev.Procurement.Application;

internal sealed class ProcurementLookup(
    ProcurementDbContext db,
    IUserDirectory users,
    IOrganisationQueries organisation,
    ISupplierQueries suppliers,
    IApprovals approvals) : IProcurementLookup
{
    public async Task<IReadOnlyList<RequisitionBrief>> FindRequisitionsAsync(Viewer viewer, string? status, string? text,
        int limit, CancellationToken ct = default)
    {
        var query = db.Requisitions.AsNoTracking();
        query = RequisitionVisibility.Widest(viewer.Permissions) switch
        {
            RequisitionScope.All => query,
            RequisitionScope.Department => query.Where(r => r.DepartmentId == viewer.DepartmentId || r.RequesterId == viewer.UserId),
            _ => query.Where(r => r.RequesterId == viewer.UserId),
        };
        if (TryStatus<RequisitionStatus>(status, out var s))
            query = query.Where(r => r.Status == s);
        if (!string.IsNullOrWhiteSpace(text))
            query = query.Where(r => r.Number.Contains(text) || r.Title.Contains(text));

        var rows = await query.OrderByDescending(r => r.Number).Take(Clamp(limit)).ToListAsync(ct);
        var names = await users.GetUsersAsync(rows.Select(r => r.RequesterId).Distinct().ToList(), ct);
        var costCentres = await CostCentreCodesAsync(ct);

        return rows.Select(r => new RequisitionBrief(r.Number, r.Title, r.Status.ToString(),
                names.GetValueOrDefault(r.RequesterId)?.DisplayName ?? "(unknown user)",
                costCentres.GetValueOrDefault(r.CostCentreId) ?? "?", r.EstimatedTotal, r.RequiredBy, r.SubmittedAt, r.ApprovedAt))
            .ToList();
    }

    public async Task<RequisitionFacts?> GetRequisitionAsync(Viewer viewer, string number, CancellationToken ct = default)
    {
        var key = number.Trim().ToUpperInvariant();
        var r = await db.Requisitions.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Number == key, ct);
        if (r is null || !await CanViewAsync(viewer, r, ct))
            return null;

        var requester = await users.GetUserAsync(r.RequesterId, ct);
        var costCentre = await organisation.GetCostCentreAsync(r.CostCentreId, ct);
        var site = await organisation.GetSiteAsync(r.DeliverToSiteId, ct);
        var rfq = await db.SourcingEvents.AsNoTracking()
            .Where(e => e.Status != SourcingEventStatus.Cancelled && e.Lines.Any(l => l.RequisitionId == r.Id))
            .OrderByDescending(e => e.Number).Select(e => e.Number).FirstOrDefaultAsync(ct);
        var order = await db.PurchaseOrders.AsNoTracking()
            .Where(p => p.Status != PurchaseOrderStatus.Cancelled && p.Lines.Any(l => l.RequisitionId == r.Id))
            .OrderByDescending(p => p.Number).Select(p => p.Number).FirstOrDefaultAsync(ct);
        var approval = await approvals.GetLatestAsync(Requisition.ApprovalDocumentType, r.Id, ct);

        return new RequisitionFacts(r.Number, r.Title, r.Justification, r.Status.ToString(),
            requester?.DisplayName ?? "(unknown user)", costCentre?.Code ?? "?", site is null ? "?" : $"{site.Code} {site.Name}",
            r.RequiredBy, r.EstimatedTotal, r.SubmittedAt, r.ApprovedAt, r.BudgetStatus.ToString(), r.BudgetAvailableAtSubmit,
            r.RejectionReason, r.CancellationReason, rfq, order,
            r.Lines.OrderBy(l => l.LineNo)
                .Select(l => new RequisitionLineBrief(l.LineNo, l.Description, l.ItemCode, l.Quantity, l.UomCode,
                    l.EstimatedUnitPrice, l.LineTotal))
                .ToList(),
            approval?.Steps.Select(s => new ApprovalStepBrief(s.Sequence, s.Name, s.ApproverName, s.Decision, s.DecidedAt, s.Comment))
                .ToList() ?? []);
    }

    public async Task<IReadOnlyList<PurchaseOrderBrief>> FindPurchaseOrdersAsync(Viewer viewer, string? status, string? text,
        int limit, CancellationToken ct = default)
    {
        if (!viewer.Has(Permissions.PurchaseOrders.View))
            return [];

        var query = db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).AsQueryable();
        if (TryStatus<PurchaseOrderStatus>(status, out var s))
            query = query.Where(o => o.Status == s);
        var rows = await query.OrderByDescending(o => o.Number).Take(200).ToListAsync(ct);
        var names = await suppliers.GetNamesAsync(rows.Select(o => o.SupplierId).Distinct().ToList(), ct);

        return rows
            .Select(o => (Order: o, Supplier: names.GetValueOrDefault(o.SupplierId) ?? "(unknown supplier)"))
            .Where(x => string.IsNullOrWhiteSpace(text) || Matches(text, x.Order.Number, x.Supplier,
                string.Join(' ', x.Order.Lines.Select(l => $"{l.RequisitionNumber} {l.Description}"))))
            .Take(Clamp(limit))
            .Select(x => new PurchaseOrderBrief(x.Order.Number, x.Order.Status.ToString(), x.Supplier,
                x.Order.Lines.Sum(l => l.LineTotal), x.Order.ExpectedDelivery, x.Order.IssuedAt, ReceivedPercent(x.Order),
                string.Join(", ", x.Order.Lines.Select(l => l.RequisitionNumber).Distinct())))
            .ToList();
    }

    public async Task<PurchaseOrderFacts?> GetPurchaseOrderAsync(Viewer viewer, string number, CancellationToken ct = default)
    {
        if (!viewer.Has(Permissions.PurchaseOrders.View))
            return null;

        var key = number.Trim().ToUpperInvariant();
        var o = await db.PurchaseOrders.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Number == key, ct);
        if (o is null)
            return null;

        var supplier = (await suppliers.GetNamesAsync([o.SupplierId], ct)).GetValueOrDefault(o.SupplierId) ?? "(unknown supplier)";
        var rfq = await db.SourcingEvents.AsNoTracking().Where(e => e.Id == o.SourcingEventId).Select(e => e.Number)
            .FirstOrDefaultAsync(ct);
        return new PurchaseOrderFacts(o.Number, o.Status.ToString(), supplier, rfq, o.Lines.Sum(l => l.LineTotal),
            o.ExpectedDelivery, o.IssuedAt, o.PaymentTermsDays, o.CancellationReason,
            o.Lines.OrderBy(l => l.LineNo)
                .Select(l => new PurchaseOrderLineBrief(l.LineNo, l.Description, l.Quantity, l.QuantityReceived, l.UomCode,
                    l.UnitPrice, l.RequisitionNumber))
                .ToList());
    }

    public async Task<IReadOnlyList<RfqBrief>> FindRfqsAsync(Viewer viewer, string? status, string? text, int limit,
        CancellationToken ct = default)
    {
        if (!viewer.Has(Permissions.Sourcing.View))
            return [];

        var query = db.SourcingEvents.AsNoTracking().Include(e => e.Quotations).AsQueryable();
        if (TryStatus<SourcingEventStatus>(status, out var s))
            query = query.Where(e => e.Status == s);
        if (!string.IsNullOrWhiteSpace(text))
            query = query.Where(e => e.Number.Contains(text) || e.Title.Contains(text));
        var rows = await query.OrderByDescending(e => e.Number).Take(Clamp(limit)).ToListAsync(ct);

        var awarded = rows.Select(e => e.Quotations.FirstOrDefault(q => q.Id == e.AwardQuotationId)).OfType<Quotation>().ToList();
        var names = await suppliers.GetNamesAsync(awarded.Select(q => q.SupplierId).Distinct().ToList(), ct);

        return rows.Select(e =>
            {
                var award = e.Status == SourcingEventStatus.Awarded ? e.Quotations.FirstOrDefault(q => q.Id == e.AwardQuotationId) : null;
                var totals = e.Quotations.Where(q => q.Status != QuotationStatus.Withdrawn).Select(q => q.Total).ToList();
                return new RfqBrief(e.Number, e.Title, e.Status.ToString(), e.ResponseDeadline, totals.Count,
                    totals.Count == 0 ? null : totals.Min(),
                    award is null ? null : names.GetValueOrDefault(award.SupplierId), award?.Total);
            })
            .ToList();
    }

    // ---- helpers ----

    /// <summary>Requester, department managers (own department), view-all roles, and anyone on the approval chain.</summary>
    private async Task<bool> CanViewAsync(Viewer viewer, Requisition r, CancellationToken ct)
    {
        if (r.RequesterId == viewer.UserId)
            return true;
        var widest = RequisitionVisibility.Widest(viewer.Permissions);
        if (widest == RequisitionScope.All || (widest == RequisitionScope.Department && r.DepartmentId == viewer.DepartmentId))
            return true;
        return await approvals.IsApproverAsync(Requisition.ApprovalDocumentType, r.Id, viewer.UserId, ct);
    }

    private async Task<Dictionary<Guid, string>> CostCentreCodesAsync(CancellationToken ct) =>
        (await organisation.GetCostCentresAsync(ct)).ToDictionary(c => c.Id, c => c.Code);

    private static decimal ReceivedPercent(PurchaseOrder o)
    {
        var ordered = o.Lines.Sum(l => l.Quantity);
        return ordered == 0 ? 0 : decimal.Round(o.Lines.Sum(l => l.QuantityReceived) / ordered * 100, 0);
    }

    private static bool Matches(string text, params string[] fields) =>
        fields.Any(f => f.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool TryStatus<T>(string? value, out T status) where T : struct, Enum =>
        Enum.TryParse(value?.Replace(" ", ""), ignoreCase: true, out status) && Enum.IsDefined(status);

    private static int Clamp(int limit) => Math.Clamp(limit, 1, 50);
}
