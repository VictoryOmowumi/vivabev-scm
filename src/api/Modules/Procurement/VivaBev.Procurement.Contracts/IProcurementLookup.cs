using VivaBev.SharedKernel.Security;

namespace VivaBev.Procurement.Contracts;

// Compact, read-only shapes for assistants (Copilot). Each lookup applies the same visibility rules as the
// module's own endpoints, so a viewer never learns more here than on screen. Money is naira.

public sealed record RequisitionBrief(
    string Number, string Title, string Status, string RequesterName, string CostCentreCode, decimal EstimatedTotal,
    DateOnly RequiredBy, DateTime? SubmittedAt, DateTime? ApprovedAt);

public sealed record RequisitionLineBrief(int LineNo, string Description, string? ItemCode, decimal Quantity, string Uom,
    decimal EstimatedUnitPrice, decimal LineTotal);

public sealed record ApprovalStepBrief(int Step, string Name, string Approver, string Decision, DateTime? DecidedAt, string? Comment);

public sealed record RequisitionFacts(
    string Number, string Title, string Justification, string Status, string RequesterName, string CostCentreCode,
    string DeliverTo, DateOnly RequiredBy, decimal EstimatedTotal, DateTime? SubmittedAt, DateTime? ApprovedAt,
    string BudgetStatus, decimal? BudgetAvailableAtSubmit, string? RejectionReason, string? CancellationReason,
    string? RfqNumber, string? PurchaseOrderNumber, IReadOnlyList<RequisitionLineBrief> Lines,
    IReadOnlyList<ApprovalStepBrief> Approval);

public sealed record PurchaseOrderBrief(
    string Number, string Status, string SupplierName, decimal Total, DateOnly ExpectedDelivery, DateTime? IssuedAt,
    decimal ReceivedPercent, string RequisitionNumbers);

public sealed record PurchaseOrderLineBrief(int LineNo, string Description, decimal Ordered, decimal Received, string Uom,
    decimal UnitPrice, string RequisitionNumber);

public sealed record PurchaseOrderFacts(
    string Number, string Status, string SupplierName, string? RfqNumber, decimal Total, DateOnly ExpectedDelivery,
    DateTime? IssuedAt, int PaymentTermsDays, string? ClosedReason, IReadOnlyList<PurchaseOrderLineBrief> Lines);

public sealed record RfqBrief(
    string Number, string Title, string Status, DateOnly ResponseDeadline, int Quotations, decimal? LowestQuote,
    string? AwardedSupplier, decimal? AwardedTotal);

public interface IProcurementLookup
{
    /// <summary>Requisitions the viewer may see, newest first. Status and text filter optionally.</summary>
    Task<IReadOnlyList<RequisitionBrief>> FindRequisitionsAsync(Viewer viewer, string? status, string? text, int limit,
        CancellationToken ct = default);

    /// <summary>One requisition by number; null if it doesn't exist or the viewer may not see it.</summary>
    Task<RequisitionFacts?> GetRequisitionAsync(Viewer viewer, string number, CancellationToken ct = default);

    /// <summary>Purchase orders (needs purchase-orders.view; otherwise empty).</summary>
    Task<IReadOnlyList<PurchaseOrderBrief>> FindPurchaseOrdersAsync(Viewer viewer, string? status, string? text, int limit,
        CancellationToken ct = default);

    Task<PurchaseOrderFacts?> GetPurchaseOrderAsync(Viewer viewer, string number, CancellationToken ct = default);

    /// <summary>RFQs (needs sourcing.view; otherwise empty).</summary>
    Task<IReadOnlyList<RfqBrief>> FindRfqsAsync(Viewer viewer, string? status, string? text, int limit,
        CancellationToken ct = default);
}
