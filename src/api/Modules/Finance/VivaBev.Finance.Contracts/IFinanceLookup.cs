using VivaBev.SharedKernel.Security;

namespace VivaBev.Finance.Contracts;

// Compact, read-only shapes for assistants (Copilot), filtered by the viewer's rights like the Finance screens.

/// <param name="InApproval">Requisitions submitted against this budget and still being approved.</param>
public sealed record BudgetBrief(
    int FiscalYear, string CostCentreCode, string CostCentreName, string DepartmentCode, decimal Budget, decimal Committed,
    decimal Spent, decimal Available, decimal InApproval);

/// <param name="Exceptions">Why lines didn't match the order or the receipt, if any.</param>
public sealed record InvoiceBrief(
    string Number, string SupplierInvoiceNumber, string SupplierName, string PurchaseOrderNumber, string Status,
    DateOnly InvoiceDate, DateOnly DueDate, decimal Total, IReadOnlyList<string> Exceptions, string? DecisionReason);

public interface IFinanceLookup
{
    /// <summary>
    /// Budgets for a fiscal year: every cost centre with finance.budgets.view, only your department's with
    /// finance.budgets.view-department, none otherwise. Optionally one cost centre by code.
    /// </summary>
    Task<IReadOnlyList<BudgetBrief>> GetBudgetsAsync(Viewer viewer, int fiscalYear, string? costCentreCode,
        CancellationToken ct = default);

    /// <summary>Supplier invoices (needs finance.invoices.view; otherwise empty). Text matches numbers and suppliers.</summary>
    Task<IReadOnlyList<InvoiceBrief>> FindInvoicesAsync(Viewer viewer, string? status, string? text, int limit,
        CancellationToken ct = default);
}
