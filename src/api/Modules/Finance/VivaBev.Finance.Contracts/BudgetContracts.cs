namespace VivaBev.Finance.Contracts;

public sealed record BudgetCheckDto(
    Guid CostCentreId, int FiscalYear, bool HasBudget, decimal Budget, decimal Committed, decimal Consumed,
    decimal Available, decimal Requested, bool IsOverBudget);

public sealed record BudgetCommitmentRequest(
    Guid CostCentreId, int FiscalYear, string DocumentType, Guid DocumentId, string DocumentNumber, decimal Amount);

public interface IBudgets
{
    /// <summary>Compares an amount with what's available in the cost centre's budget for the date's fiscal year.</summary>
    Task<BudgetCheckDto> CheckAsync(Guid costCentreId, DateTime onDate, decimal amount, CancellationToken ct = default);

    /// <summary>Reserves an amount against a budget. Call inside the caller's transaction.</summary>
    Task CommitAsync(BudgetCommitmentRequest request, CancellationToken ct = default);

    /// <summary>Releases a document's open commitments (in every budget), if it has any.</summary>
    Task ReleaseAsync(string documentType, Guid documentId, CancellationToken ct = default);

    /// <summary>
    /// Takes an amount off a document's open commitment on one budget (a purchase order closed short gives back
    /// what won't arrive). Releases it if nothing is left; does nothing if there's no open commitment.
    /// </summary>
    Task ReduceAsync(BudgetCommitmentRequest request, CancellationToken ct = default);

    /// <summary>
    /// Records spend against a cost centre's budget, moving it out of the document's open commitment as far as that
    /// goes (stock issued against an approved stock request, say). Spend beyond the commitment is still recorded.
    /// Call inside the caller's transaction.
    /// </summary>
    Task ConsumeAsync(BudgetConsumptionRequest request, CancellationToken ct = default);
}

/// <param name="CommitmentType">The document type whose open commitment the spend comes out of.</param>
/// <param name="ConsumerType">What the spend line is recorded as, e.g. "StockIssue".</param>
public sealed record BudgetConsumptionRequest(
    Guid CostCentreId, int FiscalYear, string CommitmentType, Guid CommitmentDocumentId,
    string ConsumerType, Guid ConsumerDocumentId, string ConsumerNumber, decimal Amount);

// ---- API shapes ----

public sealed record SetBudgetRequest(Guid CostCentreId, int FiscalYear, decimal Amount);

public sealed record BudgetSummaryDto(
    Guid Id, Guid CostCentreId, string CostCentreCode, string CostCentreName, int FiscalYear, string CurrencyCode,
    decimal Amount, decimal Committed, decimal Consumed, decimal Available,
    decimal InApproval,       // submitted requisitions not yet approved (from Procurement)
    string DepartmentCode);

public sealed record BudgetCommitmentDto(
    string DocumentType, Guid DocumentId, string DocumentNumber, decimal Amount, string Status,
    DateTime OpenedAt, DateTime? ClosedAt);

public sealed record BudgetDetailDto(BudgetSummaryDto Budget, IReadOnlyList<BudgetCommitmentDto> Commitments);
