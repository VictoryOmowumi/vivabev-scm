namespace VivaBev.Reporting;

/// <summary>
/// Procurement and spend for one fiscal year (July to June). Money is in naira; order and invoice values exclude
/// VAT so they compare like for like, except where a field says otherwise.
/// </summary>
public sealed record SpendReportDto(
    int FiscalYear, DateOnly From, DateOnly To, bool IsYearToDate, DateTime GeneratedAt,
    ReportHeadlineDto Headline,
    IReadOnlyList<MonthSpendDto> Months,
    IReadOnlyList<SupplierSpendDto> Suppliers,
    IReadOnlyList<CategorySpendDto> Categories,
    IReadOnlyList<CostCentreSpendDto> CostCentres,
    CycleTimeDto CycleTime,
    IReadOnlyList<AgingBucketDto> Aging);

/// <param name="Ordered">Value of orders issued in the year: cancelled orders count nothing, closed ones what arrived.</param>
/// <param name="Savings">What requisitions estimated for the ordered quantities, less what the orders cost.</param>
/// <param name="OnTimePercent">Of orders that were due, the share received in full by the expected date.</param>
/// <param name="AverageCycleDays">Requisition submitted to purchase order issued, on average.</param>
/// <param name="OnHoldValue">Invoices on hold, including VAT.</param>
/// <param name="OverdueValue">Invoices approved for payment and past due, including VAT.</param>
public sealed record ReportHeadlineDto(
    decimal Ordered, int OrdersIssued, decimal Invoiced, decimal Paid,
    decimal Savings, decimal? SavingsPercent,
    decimal? OnTimePercent, int DeliveriesMeasured,
    decimal? AverageCycleDays, int CycleSamples,
    int OnHoldCount, decimal OnHoldValue, decimal OverdueValue,
    decimal Budget, decimal BudgetCommitted, decimal BudgetSpent);

/// <param name="Month">The first day of the month.</param>
public sealed record MonthSpendDto(DateOnly Month, decimal Ordered, decimal Invoiced);

/// <param name="SupplierId">Null for the row that adds up every supplier outside the top ones.</param>
public sealed record SupplierSpendDto(
    Guid? SupplierId, string Name, decimal Ordered, decimal Invoiced, int Orders, int OnTime, int Late);

public sealed record CategorySpendDto(Guid CategoryId, string Code, string Name, decimal Ordered, int Lines);

public sealed record CostCentreSpendDto(
    Guid CostCentreId, string Code, string Name, string DepartmentCode,
    decimal Budget, decimal Committed, decimal Spent, decimal Available, decimal Ordered);

/// <summary>How long each stage takes, in days.</summary>
public sealed record CycleTimeDto(StageTimeDto SubmitToApprove, StageTimeDto ApproveToOrder, StageTimeDto OrderToReceipt);

public sealed record StageTimeDto(decimal? AverageDays, decimal? LongestDays, int Count);

/// <param name="Key">on-hold, not-due, overdue-30, overdue-60, overdue-older</param>
/// <param name="Value">Including VAT: what will be paid.</param>
public sealed record AgingBucketDto(string Key, string Label, int Count, decimal Value);
