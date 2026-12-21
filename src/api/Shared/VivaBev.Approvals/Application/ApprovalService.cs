using System.Globalization;
using Microsoft.EntityFrameworkCore;
using VivaBev.Approvals.Contracts;
using VivaBev.Approvals.Domain;
using VivaBev.Approvals.Infrastructure;
using VivaBev.Identity.Contracts;
using VivaBev.Infrastructure.Persistence;
using VivaBev.Notifications;
using VivaBev.SharedKernel.Abstractions;
using VivaBev.SharedKernel.Domain;
using VivaBev.SharedKernel.Errors;

namespace VivaBev.Approvals.Application;

internal sealed class ApprovalService(
    ApprovalsDbContext db,
    IUserDirectory users,
    IEnumerable<IApprovalOutcomeHandler> handlers,
    CrossModuleTransaction transaction,
    ICurrentUser currentUser,
    INotifier notifier,
    TimeProvider clock) : IApprovals
{
    // ---------- called by modules ----------

    public async Task StartAsync(ApprovalSubject subject, CancellationToken ct = default)
    {
        var alreadyPending = await db.Requests.AnyAsync(r =>
            r.DocumentType == subject.DocumentType &&
            r.DocumentId == subject.DocumentId &&
            r.Status == ApprovalStatus.Pending, ct);
        if (alreadyPending)
            throw new DomainException($"{subject.DocumentNumber} is already awaiting approval.");

        var requester = await users.GetUserAsync(subject.RequestedBy, ct)
            ?? throw new NotFoundException($"User {subject.RequestedBy} was not found.");

        var policy = await db.PolicySteps.AsNoTracking()
            .Where(p => p.DocumentType == subject.DocumentType && p.IsActive && subject.Amount > p.MinAmount
                        && (!p.OverBudgetOnly || subject.OverBudget))
            .OrderBy(p => p.Sequence)
            .ToListAsync(ct);

        if (policy.Count == 0)
            throw new DomainException($"No approval policy is configured for {subject.DocumentType}.");

        var approvers = new List<(string Name, Guid ApproverId)>();
        foreach (var step in policy)
        {
            var (approverId, escalated) = await ResolveAsync(step, requester, ct);
            if (approverId is null)
                throw new DomainException($"No approver found for '{step.Name}'. Ask an administrator to assign one.");
            approvers.Add((escalated ? $"{step.Name} (escalated)" : step.Name, approverId.Value));
        }

        var request = new ApprovalRequest(subject.DocumentType, subject.DocumentId, subject.DocumentNumber,
            subject.Title, subject.Amount, subject.RequestedBy, Now, approvers, subject.OverBudget);
        db.Requests.Add(request);
        await db.SaveChangesAsync(ct);

        await NotifyNextApproverAsync(request, requester.DisplayName, ct);
    }

    public async Task WithdrawAsync(string documentType, Guid documentId, CancellationToken ct = default)
    {
        var request = await db.Requests.SingleOrDefaultAsync(r =>
            r.DocumentType == documentType && r.DocumentId == documentId && r.Status == ApprovalStatus.Pending, ct);

        if (request is null)
            return;

        request.Withdraw(Now);
        await db.SaveChangesAsync(ct);
    }

    public Task<bool> IsApproverAsync(string documentType, Guid documentId, Guid userId, CancellationToken ct = default) =>
        db.Requests.AsNoTracking().AnyAsync(r =>
            r.DocumentType == documentType &&
            r.DocumentId == documentId &&
            r.Steps.Any(s => s.ApproverId == userId), ct);

    public async Task<IReadOnlyList<ApprovalTaskDto>> GetInboxAsync(Guid userId, CancellationToken ct = default)
    {
        // Same rule as the inbox endpoint: pending requests whose current step is this user's
        var requests = await db.Requests.AsNoTracking()
            .Include(r => r.Steps)
            .Where(r => r.Status == ApprovalStatus.Pending &&
                        r.Steps.Where(s => s.Decision == StepDecision.Pending)
                            .OrderBy(s => s.Sequence)
                            .Select(s => s.ApproverId)
                            .FirstOrDefault() == userId)
            .OrderBy(r => r.RequestedAt)
            .ToListAsync(ct);
        var requesters = await users.GetUsersAsync(requests.Select(r => r.RequestedBy).Distinct().ToList(), ct);

        return requests.Select(r => new ApprovalTaskDto(
                r.Id, r.DocumentType, r.DocumentId, r.DocumentNumber, r.Title, r.Amount,
                requesters.GetValueOrDefault(r.RequestedBy)?.DisplayName ?? "(unknown user)", r.RequestedAt,
                r.CurrentStep!.Name, r.CurrentStep.Sequence, r.Steps.Count, r.OverBudget))
            .ToList();
    }

    public async Task<ApprovalStatusDto?> GetLatestAsync(string documentType, Guid documentId,
        CancellationToken ct = default)
    {
        var request = await db.Requests.AsNoTracking()
            .Include(r => r.Steps)
            .Where(r => r.DocumentType == documentType && r.DocumentId == documentId)
            .OrderByDescending(r => r.RequestedAt)
            .FirstOrDefaultAsync(ct);

        if (request is null)
            return null;

        var approvers = await users.GetUsersAsync(request.Steps.Select(s => s.ApproverId).ToList(), ct);

        return new ApprovalStatusDto(
            request.Id, request.DocumentNumber, request.Status.ToString(), request.Amount,
            request.Steps.OrderBy(s => s.Sequence)
                .Select(s => new ApprovalStepDto(
                    s.Sequence, s.Name, s.ApproverId,
                    approvers.GetValueOrDefault(s.ApproverId)?.DisplayName ?? "(unknown user)",
                    s.Decision.ToString(), s.DecidedAt, s.Comment))
                .ToList());
    }

    // ---------- called by the approvals endpoints ----------

    public Task ApproveAsync(Guid requestId, string? comment, CancellationToken ct) =>
        transaction.RunAsync(async () =>
        {
            var (request, me) = await LoadForDecisionAsync(requestId, ct);
            request.Approve(me, comment, Now);
            await db.SaveChangesAsync(ct);

            if (request.Status == ApprovalStatus.Approved)
            {
                await HandlerFor(request.DocumentType).ApplyApprovedAsync(request.DocumentId, ct);
                await notifier.NotifyAsync(new NotificationRequest(request.RequestedBy, NotificationKinds.Approved,
                    $"{request.DocumentNumber} was approved", request.Title,
                    DocumentLink(request.DocumentType, request.DocumentId)), ct);
            }
            else
            {
                var requester = await users.GetUserAsync(request.RequestedBy, ct);
                await NotifyNextApproverAsync(request, requester?.DisplayName ?? "someone", ct);
            }
        }, ct);

    public Task RejectAsync(Guid requestId, string? comment, CancellationToken ct) =>
        transaction.RunAsync(async () =>
        {
            var (request, me) = await LoadForDecisionAsync(requestId, ct);
            request.Reject(me, comment ?? string.Empty, Now);
            await db.SaveChangesAsync(ct);

            await HandlerFor(request.DocumentType).ApplyRejectedAsync(request.DocumentId, comment!.Trim(), ct);

            var approver = await users.GetUserAsync(me, ct);
            await notifier.NotifyAsync(new NotificationRequest(request.RequestedBy, NotificationKinds.Rejected,
                $"{request.DocumentNumber} was rejected",
                $"{approver?.DisplayName ?? "The approver"}: {comment!.Trim()}",
                DocumentLink(request.DocumentType, request.DocumentId)), ct);
        }, ct);

    // ---------- helpers ----------

    /// <summary>Tells whoever's turn it is now. Inside the caller's transaction, so it's only kept if the step is.</summary>
    private async Task NotifyNextApproverAsync(ApprovalRequest request, string requesterName, CancellationToken ct)
    {
        if (request.CurrentStep is not { } step)
            return;

        var amount = request.Amount.ToString("#,0", CultureInfo.InvariantCulture);
        await notifier.NotifyAsync(new NotificationRequest(step.ApproverId, NotificationKinds.ApprovalNeeded,
            $"{request.DocumentNumber} needs your approval",
            $"{request.Title} · ₦{amount} · from {requesterName}",
            $"/approvals?item={request.Id}"), ct);
    }

    /// <summary>Where each kind of document lives in the app.</summary>
    private static string DocumentLink(string documentType, Guid documentId) => documentType switch
    {
        "Requisition" => $"/requisitions/{documentId}",
        "StockRequest" => $"/stock-requests/{documentId}",
        "SourcingAward" => $"/sourcing/{documentId}",
        _ => "/approvals?tab=decided",
    };

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Who approves a step. Nobody approves their own document: when a role step would land on the requester
    /// (a Procurement manager recommending their own award, a head of department raising their own requisition),
    /// it goes to someone else in the role, or else up to the requester's manager.
    /// </summary>
    private async Task<(Guid? ApproverId, bool Escalated)> ResolveAsync(ApprovalPolicyStep step, UserSummaryDto requester,
        CancellationToken ct)
    {
        IReadOnlyList<UserSummaryDto> candidates;
        switch (step.Rule)
        {
            case ApproverRule.RequesterManager:
                return (requester.ManagerId, false);
            case ApproverRule.DepartmentRole:
                candidates = await users.GetUsersInRoleAsync(step.RoleName!, requester.DepartmentId, ct);
                break;
            case ApproverRule.Role:
                candidates = await users.GetUsersInRoleAsync(step.RoleName!, null, ct);
                break;
            default:
                return (null, false);
        }

        var someoneElse = candidates.FirstOrDefault(u => u.Id != requester.Id && u.IsActive);
        if (someoneElse is not null)
            return (someoneElse.Id, false);

        // The requester is the only one in the role: escalate, or report no approver if the role is empty
        return candidates.Any(u => u.Id == requester.Id) && requester.ManagerId is { } manager
            ? (manager, true)
            : (null, false);
    }

    private async Task<(ApprovalRequest Request, Guid Me)> LoadForDecisionAsync(Guid requestId, CancellationToken ct)
    {
        var me = currentUser.UserId ?? throw new ForbiddenException("You must be signed in.");

        var request = await db.Requests
            .Include(r => r.Steps)
            .SingleOrDefaultAsync(r => r.Id == requestId, ct)
            ?? throw new NotFoundException($"Approval request {requestId} was not found.");

        if (request.Status != ApprovalStatus.Pending)
            throw new DomainException($"This request is already {request.Status}.");
        if (request.CurrentStep?.ApproverId != me)
            throw new ForbiddenException("This approval is not waiting for you.");

        return (request, me);
    }

    private IApprovalOutcomeHandler HandlerFor(string documentType) =>
        handlers.SingleOrDefault(h => h.DocumentType == documentType)
        ?? throw new InvalidOperationException($"No approval outcome handler is registered for {documentType}.");
}
