using Microsoft.EntityFrameworkCore;
using VivaBev.Finance.Contracts;
using VivaBev.Finance.Domain.Invoices;
using VivaBev.Finance.Infrastructure;
using VivaBev.Identity.Contracts;
using VivaBev.Procurement.Contracts;
using VivaBev.SharedKernel.Security;
using VivaBev.Suppliers.Contracts;

namespace VivaBev.Finance.Application;

internal sealed class FinanceLookup(
    FinanceDbContext db,
    IOrganisationQueries organisation,
    IRequisitionQueries requisitions,
    ISupplierQueries suppliers) : IFinanceLookup
{
    public async Task<IReadOnlyList<BudgetBrief>> GetBudgetsAsync(Viewer viewer, int fiscalYear, string? costCentreCode,
        CancellationToken ct = default)
    {
        var all = viewer.Has(Permissions.Finance.ViewBudgets);
        if (!all && !viewer.Has(Permissions.Finance.ViewDepartmentBudgets))
            return [];

        var costCentres = (await organisation.GetCostCentresAsync(ct))
            .Where(c => all || c.DepartmentId == viewer.DepartmentId)
            .Where(c => string.IsNullOrWhiteSpace(costCentreCode) || c.Code.Equals(costCentreCode.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToDictionary(c => c.Id);
        var ids = costCentres.Keys.ToList();

        var budgets = await db.Budgets.AsNoTracking().Include(b => b.Commitments)
            .Where(b => b.FiscalYear == fiscalYear && ids.Contains(b.CostCentreId))
            .ToListAsync(ct);
        var inApproval = await requisitions.GetInApprovalTotalsAsync(fiscalYear, ct);

        return budgets
            .Select(b =>
            {
                var c = costCentres[b.CostCentreId];
                return new BudgetBrief(fiscalYear, c.Code, c.Name, c.DepartmentCode, b.Amount, b.Committed, b.Consumed,
                    b.Available, inApproval.GetValueOrDefault(b.CostCentreId));
            })
            .OrderBy(b => b.CostCentreCode)
            .ToList();
    }

    public async Task<IReadOnlyList<InvoiceBrief>> FindInvoicesAsync(Viewer viewer, string? status, string? text, int limit,
        CancellationToken ct = default)
    {
        if (!viewer.Has(Permissions.Finance.ViewInvoices))
            return [];

        var query = db.SupplierInvoices.AsNoTracking().Include(i => i.Lines).AsQueryable();
        if (Enum.TryParse<InvoiceStatus>(status?.Replace(" ", ""), ignoreCase: true, out var wanted) && Enum.IsDefined(wanted))
            query = query.Where(i => i.Status == wanted);
        var invoices = await query.OrderByDescending(i => i.Number).Take(200).ToListAsync(ct);
        var names = await suppliers.GetNamesAsync(invoices.Select(i => i.SupplierId).Distinct().ToList(), ct);

        return invoices
            .Select(i => (Invoice: i, Supplier: names.GetValueOrDefault(i.SupplierId) ?? "(unknown supplier)"))
            .Where(x => string.IsNullOrWhiteSpace(text) ||
                        new[] { x.Invoice.Number, x.Invoice.SupplierInvoiceNumber, x.Invoice.PurchaseOrderNumber, x.Supplier }
                            .Any(f => f.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Take(Math.Clamp(limit, 1, 50))
            .Select(x => new InvoiceBrief(x.Invoice.Number, x.Invoice.SupplierInvoiceNumber, x.Supplier,
                x.Invoice.PurchaseOrderNumber, x.Invoice.Status.ToString(), x.Invoice.InvoiceDate, x.Invoice.DueDate,
                x.Invoice.Total,
                x.Invoice.Lines.Where(l => l.Exception is not null).Select(l => $"Line {l.LineNo}: {l.Exception}").ToList(),
                x.Invoice.DecisionReason))
            .ToList();
    }
}
