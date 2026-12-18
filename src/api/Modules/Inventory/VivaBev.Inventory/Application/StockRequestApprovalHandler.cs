using Microsoft.EntityFrameworkCore;
using VivaBev.Approvals.Contracts;
using VivaBev.Finance.Contracts;
using VivaBev.Inventory.Domain.Stock;
using VivaBev.Inventory.Infrastructure;
using VivaBev.SharedKernel.Errors;
using VivaBev.SharedKernel.Time;

namespace VivaBev.Inventory.Application;

/// <summary>
/// Applies the approval decision on a stock request. Approved: the warehouse can issue it, and its estimated value is
/// reserved against the cost centre's budget until the stock is issued. Runs inside the approval's transaction.
/// </summary>
internal sealed class StockRequestApprovalHandler(InventoryDbContext db, IBudgets budgets, TimeProvider clock)
    : IApprovalOutcomeHandler
{
    public string DocumentType => StockRequest.ApprovalDocumentType;

    public async Task ApplyApprovedAsync(Guid documentId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var request = await LoadAsync(documentId, ct);
        var fiscalYear = FiscalCalendar.FiscalYearOf(now);
        request.MarkApproved(fiscalYear, now);
        await db.SaveChangesAsync(ct);

        await budgets.CommitAsync(new BudgetCommitmentRequest(request.CostCentreId, fiscalYear,
            StockRequest.ApprovalDocumentType, request.Id, request.Number, request.EstimatedValue), ct);
    }

    public async Task ApplyRejectedAsync(Guid documentId, string reason, CancellationToken ct)
    {
        var request = await LoadAsync(documentId, ct);
        request.MarkRejected(reason, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
    }

    private async Task<StockRequest> LoadAsync(Guid id, CancellationToken ct) =>
        await db.StockRequests.SingleOrDefaultAsync(r => r.Id == id, ct)
        ?? throw new NotFoundException($"Stock request {id} was not found.");
}
