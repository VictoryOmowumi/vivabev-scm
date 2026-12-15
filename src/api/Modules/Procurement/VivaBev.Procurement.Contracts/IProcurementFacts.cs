namespace VivaBev.Procurement.Contracts;

/// <summary>
/// One purchase order line, valued for reporting. Ordered is quantity × price; Received is what has arrived, at the
/// same price; Estimated is what the requisition expected that quantity to cost.
/// </summary>
public sealed record OrderLineFact(Guid CostCentreId, Guid CategoryId, decimal Ordered, decimal Received, decimal Estimated);

/// <summary>An issued purchase order (any status after issue, including cancelled and closed).</summary>
public sealed record OrderFact(
    Guid Id, string Number, string Status, Guid SupplierId, DateTime IssuedAt, DateOnly ExpectedDelivery,
    IReadOnlyList<OrderLineFact> Lines);

/// <summary>A submitted requisition and when it reached each stage. OrderIssuedAt is its purchase order's issue time.</summary>
public sealed record RequisitionFact(
    Guid Id, string Number, string Status, Guid DepartmentId, Guid CostCentreId, decimal EstimatedTotal,
    DateTime SubmittedAt, DateTime? ApprovedAt, DateTime? OrderIssuedAt);

/// <summary>Read-only facts for reports. Times are UTC; the range is [from, to).</summary>
public interface IProcurementFacts
{
    Task<IReadOnlyList<OrderFact>> GetOrdersIssuedAsync(DateTime from, DateTime to, CancellationToken ct = default);

    Task<IReadOnlyList<RequisitionFact>> GetRequisitionsSubmittedAsync(DateTime from, DateTime to, CancellationToken ct = default);
}
