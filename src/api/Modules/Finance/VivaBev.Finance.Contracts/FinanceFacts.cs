namespace VivaBev.Finance.Contracts;

/// <summary>A supplier invoice for reporting. Subtotal excludes VAT; Total includes it.</summary>
public sealed record InvoiceFact(
    Guid Id, string Number, string Status, Guid SupplierId, Guid PurchaseOrderId, DateOnly InvoiceDate, DateOnly DueDate,
    decimal Subtotal, decimal Total, DateOnly? PaidOn);

/// <summary>A cost centre's budget for a fiscal year. Committed is reserved but not yet spent; Consumed is spent.</summary>
public sealed record BudgetFact(Guid CostCentreId, decimal Amount, decimal Committed, decimal Consumed);

/// <summary>Read-only facts for reports.</summary>
public interface IFinanceFacts
{
    /// <summary>
    /// Invoices dated in [from, to], plus every invoice still unpaid whatever its date (for aging).
    /// Rejected invoices are left out.
    /// </summary>
    Task<IReadOnlyList<InvoiceFact>> GetInvoicesAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    Task<IReadOnlyList<BudgetFact>> GetBudgetsAsync(int fiscalYear, CancellationToken ct = default);
}
