using Microsoft.EntityFrameworkCore;
using VivaBev.Finance.Contracts;
using VivaBev.Finance.Domain.Invoices;
using VivaBev.Finance.Infrastructure;

namespace VivaBev.Finance.Application;

internal sealed class FinanceFacts(FinanceDbContext db) : IFinanceFacts
{
    public async Task<IReadOnlyList<InvoiceFact>> GetInvoicesAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var invoices = await db.SupplierInvoices.AsNoTracking().Include(i => i.Lines)
            .Where(i => i.Status != InvoiceStatus.Rejected &&
                        ((i.InvoiceDate >= from && i.InvoiceDate <= to) || i.Status != InvoiceStatus.Paid))
            .ToListAsync(ct);

        return invoices.Select(i => new InvoiceFact(i.Id, i.Number, i.Status.ToString(), i.SupplierId, i.PurchaseOrderId,
                i.InvoiceDate, i.DueDate, i.Subtotal, i.Total, i.PaidOn))
            .ToList();
    }

    public async Task<IReadOnlyList<BudgetFact>> GetBudgetsAsync(int fiscalYear, CancellationToken ct = default)
    {
        var budgets = await db.Budgets.AsNoTracking().Include(b => b.Commitments)
            .Where(b => b.FiscalYear == fiscalYear)
            .ToListAsync(ct);
        return budgets.Select(b => new BudgetFact(b.CostCentreId, b.Amount, b.Committed, b.Consumed)).ToList();
    }
}
