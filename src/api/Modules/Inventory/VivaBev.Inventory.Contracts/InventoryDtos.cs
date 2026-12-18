namespace VivaBev.Inventory.Contracts;

// ---- requests ----

public sealed record ReceiveLineRequest(Guid PurchaseOrderLineId, decimal QuantityAccepted, decimal QuantityRejected,
    string? RejectionReason);

public sealed record ReceiveGoodsRequest(Guid PurchaseOrderId, string? DeliveryNoteNumber, string? Notes,
    IReadOnlyList<ReceiveLineRequest> Lines);

// ---- responses ----

/// <summary>An order due in at the warehouse, with what's still to come.</summary>
public sealed record ReceivableOrderSummaryDto(
    Guid Id, string Number, string Status, Guid SupplierId, string SupplierName, Guid SiteId, string SiteCode,
    string SiteName, DateOnly ExpectedDelivery, int LinesOutstanding, int LineCount, decimal Total);

public sealed record ReceivableOrderLineDto(
    Guid Id, int LineNo, string? ItemCode, string Description, string UomCode, decimal Ordered, decimal Received,
    decimal Outstanding, bool Stocked);

public sealed record ReceivableOrderDetailDto(
    Guid Id, string Number, string Status, Guid SupplierId, string SupplierName, Guid SiteId, string SiteCode,
    string SiteName, DateOnly ExpectedDelivery, IReadOnlyList<ReceivableOrderLineDto> Lines,
    IReadOnlyList<GoodsReceiptSummaryDto> Receipts);

public sealed record GoodsReceiptSummaryDto(
    Guid Id, string Number, Guid PurchaseOrderId, string PurchaseOrderNumber, string SupplierName, string SiteCode,
    string? DeliveryNoteNumber, string ReceivedByName, DateTime ReceivedAt, int LineCount, decimal AcceptedValue,
    bool HasRejections);

public sealed record GoodsReceiptLineDto(
    int LineNo, string? ItemCode, string Description, string UomCode, decimal QuantityAccepted, decimal QuantityRejected,
    string? RejectionReason, decimal UnitPrice, decimal AcceptedValue);

public sealed record GoodsReceiptDetailDto(
    Guid Id, string Number, Guid PurchaseOrderId, string PurchaseOrderNumber, Guid SupplierId, string SupplierName,
    string SiteCode, string SiteName, string? DeliveryNoteNumber, string? Notes, string ReceivedByName,
    DateTime ReceivedAt, decimal AcceptedValue, IReadOnlyList<GoodsReceiptLineDto> Lines);

/// <summary>Stock of one item at one site: the sum of its movements, valued at the average cost.</summary>
public sealed record StockBalanceDto(
    Guid SiteId, string SiteCode, Guid ItemId, string ItemCode, string Description, string UomCode, decimal OnHand,
    decimal AverageCost, decimal Value, DateTime LastMovementAt);

/// <summary>One line in an item's stock ledger. DocumentType is GoodsReceipt, StockRequest or StockCount.</summary>
public sealed record StockMovementDto(DateTime OccurredAt, string DocumentType, Guid DocumentId, string DocumentNumber,
    decimal Quantity, decimal UnitCost);

/// <summary>Read-only facts about deliveries, for reports.</summary>
public interface IReceiptFacts
{
    /// <summary>When the last goods receipt was recorded against each order. Orders with no receipt are left out.</summary>
    Task<IReadOnlyDictionary<Guid, DateTime>> GetLastReceiptTimesAsync(
        IReadOnlyCollection<Guid> purchaseOrderIds, CancellationToken ct = default);
}

/// <summary>
/// An item's stock at a site for assistants (Copilot). Reserved is what open stock requests are waiting for.
/// AverageCost is only filled in for people who can see the warehouse (inventory.view).
/// </summary>
public sealed record StockBrief(
    string SiteCode, string ItemCode, string Description, string Uom, decimal OnHand, decimal Reserved, decimal? AverageCost,
    DateTime LastMovementAt);

public interface IInventoryLookup
{
    /// <summary>
    /// Stock on hand, optionally filtered by item text and site code. Needs inventory.view or
    /// inventory.stock.request; otherwise empty.
    /// </summary>
    Task<IReadOnlyList<StockBrief>> FindStockAsync(VivaBev.SharedKernel.Security.Viewer viewer, string? text, string? siteCode,
        int limit, CancellationToken ct = default);
}
