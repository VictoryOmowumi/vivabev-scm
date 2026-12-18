using Microsoft.EntityFrameworkCore;
using VivaBev.Approvals.Contracts;
using VivaBev.Catalogue.Contracts;
using VivaBev.Finance.Contracts;
using VivaBev.Identity.Contracts;
using VivaBev.Infrastructure.Persistence;
using VivaBev.Inventory.Contracts;
using VivaBev.Inventory.Domain;
using VivaBev.Inventory.Domain.Stock;
using VivaBev.Inventory.Infrastructure;
using VivaBev.SharedKernel.Abstractions;
using VivaBev.SharedKernel.Domain;
using VivaBev.SharedKernel.Errors;
using VivaBev.SharedKernel.Time;

namespace VivaBev.Inventory.Application;

/// <summary>
/// Raises stock requests, sends them for approval, and issues them. An issue, the stock it takes out and the charge
/// to the cost centre's budget are saved together.
/// </summary>
internal sealed class StockRequestService(
    InventoryDbContext db,
    StockLedger ledger,
    IApprovals approvals,
    IBudgets budgets,
    CrossModuleTransaction transaction,
    ICatalogueQueries catalogue,
    IOrganisationQueries organisation,
    IUserDirectory users,
    IDocumentNumberGenerator numbers,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    public async Task<(Guid Id, string Number)> CreateAsync(CreateStockRequestRequest request, CancellationToken ct)
    {
        var me = Me();
        var requester = await users.GetUserAsync(me, ct) ?? throw new ForbiddenException("Your account was not found.");

        var costCentre = await organisation.GetCostCentreAsync(request.CostCentreId, ct)
            ?? throw new DomainException("Choose a cost centre.");
        if (!costCentre.IsActive)
            throw new DomainException($"{costCentre.Code} is no longer active.");
        if (costCentre.DepartmentId != requester.DepartmentId)
            throw new DomainException("Charge the request to one of your own department's cost centres.");

        var site = await organisation.GetSiteAsync(request.SiteId, ct) ?? throw new DomainException("Choose a site.");
        var balances = await ledger.AtSiteAsync(site.Id, request.Lines.Select(l => l.ItemId).ToList(), ct);

        var items = new List<RequestedItem>();
        var estimatedValue = 0m;
        foreach (var line in request.Lines.Where(l => l.Quantity != 0))
        {
            var item = await catalogue.GetItemAsync(line.ItemId, ct) ?? throw new DomainException("An item was not found.");
            if (!item.IsStocked)
                throw new DomainException($"{item.Name} isn't a stocked item. Raise a requisition to buy it.");
            if (!balances.TryGetValue(item.Id, out var balance) || balance.OnHand <= 0)
                throw new DomainException($"There's no {item.Name} in stock at {site.Name}.");
            items.Add(new RequestedItem(item.Id, item.Code, item.Name, item.BaseUomCode, line.Quantity));
            estimatedValue += line.Quantity * balance.AverageCost;
        }

        var now = Now();
        StockRequest stockRequest = null!;
        await transaction.RunAsync(async () =>
        {
            stockRequest = new StockRequest(await numbers.NextAsync("SR", ct), site.Id, costCentre.Id, me,
                request.Purpose, request.NeededBy, now, items, decimal.Round(estimatedValue, 2));
            db.StockRequests.Add(stockRequest);

            // Stock with no recorded cost spends nothing, so there's nothing to approve
            if (stockRequest.EstimatedValue == 0)
                stockRequest.MarkApproved(FiscalCalendar.FiscalYearOf(now), now);
            await db.SaveChangesAsync(ct);

            if (stockRequest.Status == StockRequestStatus.AwaitingApproval)
                await approvals.StartAsync(new ApprovalSubject(
                    StockRequest.ApprovalDocumentType, stockRequest.Id, stockRequest.Number,
                    TitleOf(stockRequest, site.Name), stockRequest.EstimatedValue, me), ct);
        }, ct);
        return (stockRequest.Id, stockRequest.Number);
    }

    private static string TitleOf(StockRequest request, string siteName) =>
        $"Stock from {siteName}: {(request.Purpose.Length > 120 ? request.Purpose[..119] + "…" : request.Purpose)}";

    public Task IssueAsync(Guid id, IssueStockRequest request, CancellationToken ct) =>
        transaction.RunAsync(async () =>
        {
            var stockRequest = await LoadAsync(id, ct);
            if (request.Lines.Select(l => l.LineId).Distinct().Count() != request.Lines.Count)
                throw new DomainException("A line appears twice.");

            var issued = stockRequest.Issue(request.Lines.ToDictionary(l => l.LineId, l => l.Quantity), Now());

            // Stock can't go below zero: hold the items, then check each against what's on hand at the site now
            var itemIds = issued.Select(i => i.Line.ItemId).ToList();
            var value = 0m;
            await ledger.RunLockedAsync(stockRequest.SiteId, itemIds, async () =>
            {
                var balances = await ledger.AtSiteAsync(stockRequest.SiteId, itemIds, ct);
                foreach (var (line, quantity) in issued)
                {
                    var onHand = balances.GetValueOrDefault(line.ItemId)?.OnHand ?? 0;
                    if (quantity > onHand)
                        throw new DomainException($"Only {onHand:0.####} {line.UomCode} of {line.Description} is in stock.");

                    var unitCost = balances[line.ItemId].AverageCost;
                    value += quantity * unitCost;
                    db.StockMovements.Add(new StockMovement(stockRequest.SiteId, line.ItemId, line.ItemCode, line.Description,
                        line.UomCode, -quantity, unitCost, StockMovement.IssueDocumentType,
                        stockRequest.Id, stockRequest.Number, stockRequest.LastIssuedAt!.Value));
                }

                await db.SaveChangesAsync(ct);
            }, ct);

            // What left the shelf is spent from the cost centre's budget, out of the request's reservation
            await budgets.ConsumeAsync(new BudgetConsumptionRequest(stockRequest.CostCentreId, FiscalYearOf(stockRequest),
                StockRequest.ApprovalDocumentType, stockRequest.Id, StockIssueBudgetType, stockRequest.Id,
                stockRequest.Number, decimal.Round(value, 2)), ct);

            // Fully issued: whatever is left of the reservation (average cost moved, say) goes back
            if (stockRequest.Status == StockRequestStatus.Issued)
                await budgets.ReleaseAsync(StockRequest.ApprovalDocumentType, stockRequest.Id, ct);
        }, ct);

    /// <summary>How an issue is recorded on the budget.</summary>
    public const string StockIssueBudgetType = "StockIssue";

    public Task RejectAsync(Guid id, string reason, CancellationToken ct) =>
        transaction.RunAsync(async () =>
        {
            var stockRequest = await LoadAsync(id, ct);
            stockRequest.Reject(reason, Me(), Now());
            await db.SaveChangesAsync(ct);
            await budgets.ReleaseAsync(StockRequest.ApprovalDocumentType, stockRequest.Id, ct);
        }, ct);

    public Task CloseAsync(Guid id, string reason, CancellationToken ct) =>
        transaction.RunAsync(async () =>
        {
            var stockRequest = await LoadAsync(id, ct);
            stockRequest.CloseShort(reason, Me(), Now());
            await db.SaveChangesAsync(ct);
            await budgets.ReleaseAsync(StockRequest.ApprovalDocumentType, stockRequest.Id, ct);
        }, ct);

    public Task CancelAsync(Guid id, CancellationToken ct) =>
        transaction.RunAsync(async () =>
        {
            var stockRequest = await LoadAsync(id, ct);
            var inApproval = stockRequest.Status == StockRequestStatus.AwaitingApproval;
            stockRequest.Cancel(Me(), Now());
            await db.SaveChangesAsync(ct);

            if (inApproval)
                await approvals.WithdrawAsync(StockRequest.ApprovalDocumentType, stockRequest.Id, ct);
            else
                await budgets.ReleaseAsync(StockRequest.ApprovalDocumentType, stockRequest.Id, ct);
        }, ct);

    // Requests approved before approvals existed have no year of their own: charge the current one
    private int FiscalYearOf(StockRequest request) => request.BudgetFiscalYear ?? FiscalCalendar.FiscalYearOf(Now());

    private async Task<StockRequest> LoadAsync(Guid id, CancellationToken ct) =>
        await db.StockRequests.Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, ct)
        ?? throw new NotFoundException($"Stock request {id} was not found.");

    private Guid Me() => currentUser.UserId ?? throw new ForbiddenException("You must be signed in.");

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;
}
