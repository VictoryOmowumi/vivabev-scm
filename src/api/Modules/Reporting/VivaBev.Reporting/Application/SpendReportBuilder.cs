using VivaBev.Finance.Contracts;
using VivaBev.Procurement.Contracts;

namespace VivaBev.Reporting.Application;

/// <summary>Everything the report is built from, already fetched from the modules.</summary>
public sealed record SpendReportInputs(
    int FiscalYear,
    DateOnly Today,
    DateTime Now,
    IReadOnlyList<OrderFact> Orders,
    IReadOnlyList<RequisitionFact> Requisitions,
    IReadOnlyDictionary<Guid, DateTime> LastReceiptTimes,
    IReadOnlyList<InvoiceFact> Invoices,
    IReadOnlyList<BudgetFact> Budgets,
    IReadOnlyDictionary<Guid, string> SupplierNames,
    IReadOnlyDictionary<Guid, (string Code, string Name)> Categories,
    IReadOnlyDictionary<Guid, (string Code, string Name, string DepartmentCode)> CostCentres);

/// <summary>Turns module facts into the spend report. Pure: no I/O, so it's tested directly.</summary>
public static class SpendReportBuilder
{
    public const int TopSuppliers = 8;

    public static (DateOnly From, DateOnly To) PeriodOf(int fiscalYear) =>
        (new DateOnly(fiscalYear - 1, 7, 1), new DateOnly(fiscalYear, 6, 30));

    public static SpendReportDto Build(SpendReportInputs input)
    {
        var (from, to) = PeriodOf(input.FiscalYear);
        var live = input.Orders.Where(o => o.Status != "Cancelled").ToList();
        var invoicesInYear = input.Invoices.Where(i => i.InvoiceDate >= from && i.InvoiceDate <= to).ToList();

        // ---- headline ----
        var ordered = live.Sum(Value);
        var estimated = live.SelectMany(o => o.Lines).Sum(l => l.Estimated);
        var orderedFull = live.SelectMany(o => o.Lines).Sum(l => l.Ordered);
        var savings = estimated - orderedFull;
        var deliveries = live.Select(o => (Order: o, OnTime: Delivery(o, input))).Where(d => d.OnTime is not null).ToList();
        var cycle = input.Requisitions.Where(r => r.OrderIssuedAt is not null)
            .Select(r => Days(r.SubmittedAt, r.OrderIssuedAt!.Value)).ToList();
        var aging = Aging(input.Invoices, input.Today);

        var headline = new ReportHeadlineDto(
            Ordered: ordered,
            OrdersIssued: live.Count,
            Invoiced: invoicesInYear.Sum(i => i.Subtotal),
            Paid: input.Invoices.Where(i => i.Status == "Paid" && i.PaidOn >= from && i.PaidOn <= to).Sum(i => i.Total),
            Savings: savings,
            SavingsPercent: estimated == 0 ? null : decimal.Round(savings / estimated * 100, 1),
            OnTimePercent: deliveries.Count == 0 ? null : decimal.Round(deliveries.Count(d => d.OnTime == true) * 100m / deliveries.Count, 1),
            DeliveriesMeasured: deliveries.Count,
            AverageCycleDays: cycle.Count == 0 ? null : decimal.Round(cycle.Average(), 1),
            CycleSamples: cycle.Count,
            OnHoldCount: aging.Single(a => a.Key == "on-hold").Count,
            OnHoldValue: aging.Single(a => a.Key == "on-hold").Value,
            OverdueValue: aging.Where(a => a.Key.StartsWith("overdue")).Sum(a => a.Value),
            Budget: input.Budgets.Sum(b => b.Amount),
            BudgetCommitted: input.Budgets.Sum(b => b.Committed),
            BudgetSpent: input.Budgets.Sum(b => b.Consumed));

        // ---- by month (all twelve, so the chart's axis is the whole year) ----
        var months = Enumerable.Range(0, 12).Select(k => from.AddMonths(k)).Select(m => new MonthSpendDto(m,
                live.Where(o => SameMonth(DateOnly.FromDateTime(o.IssuedAt), m)).Sum(Value),
                invoicesInYear.Where(i => SameMonth(i.InvoiceDate, m)).Sum(i => i.Subtotal)))
            .ToList();

        // ---- by supplier: the biggest, then everyone else in one row ----
        var bySupplier = live.GroupBy(o => o.SupplierId)
            .Select(g => new SupplierSpendDto(g.Key, input.SupplierNames.GetValueOrDefault(g.Key) ?? "(unknown supplier)",
                g.Sum(Value), invoicesInYear.Where(i => i.SupplierId == g.Key).Sum(i => i.Subtotal), g.Count(),
                deliveries.Count(d => d.Order.SupplierId == g.Key && d.OnTime == true),
                deliveries.Count(d => d.Order.SupplierId == g.Key && d.OnTime == false)))
            .OrderByDescending(s => s.Ordered).ThenBy(s => s.Name)
            .ToList();
        var suppliers = bySupplier.Take(TopSuppliers).ToList();
        var rest = bySupplier.Skip(TopSuppliers).ToList();
        if (rest.Count > 0)
            suppliers.Add(new SupplierSpendDto(null, $"{rest.Count} other supplier{(rest.Count == 1 ? "" : "s")}",
                rest.Sum(s => s.Ordered), rest.Sum(s => s.Invoiced), rest.Sum(s => s.Orders), rest.Sum(s => s.OnTime),
                rest.Sum(s => s.Late)));

        // ---- by category ----
        var categories = live.SelectMany(o => o.Lines.Select(l => (Line: l, o.Status)))
            .GroupBy(x => x.Line.CategoryId)
            .Select(g =>
            {
                var (code, name) = input.Categories.TryGetValue(g.Key, out var c) ? c : ("?", "Uncategorised");
                return new CategorySpendDto(g.Key, code, name, g.Sum(x => LineValue(x.Line, x.Status)), g.Count());
            })
            .OrderByDescending(c => c.Ordered)
            .ToList();

        // ---- by cost centre: every budgeted one, plus any that ordered without a budget ----
        var orderedByCostCentre = live.SelectMany(o => o.Lines.Select(l => (Line: l, o.Status)))
            .GroupBy(x => x.Line.CostCentreId)
            .ToDictionary(g => g.Key, g => g.Sum(x => LineValue(x.Line, x.Status)));
        var budgets = input.Budgets.ToDictionary(b => b.CostCentreId);
        var costCentres = budgets.Keys.Union(orderedByCostCentre.Keys)
            .Select(id =>
            {
                var b = budgets.GetValueOrDefault(id);
                var (code, name, department) = input.CostCentres.TryGetValue(id, out var c) ? c : ("?", "(unknown cost centre)", "?");
                return new CostCentreSpendDto(id, code, name, department, b?.Amount ?? 0, b?.Committed ?? 0, b?.Consumed ?? 0,
                    (b?.Amount ?? 0) - (b?.Committed ?? 0) - (b?.Consumed ?? 0), orderedByCostCentre.GetValueOrDefault(id));
            })
            .OrderBy(c => c.DepartmentCode).ThenBy(c => c.Code)
            .ToList();

        // ---- cycle time ----
        var cycleTime = new CycleTimeDto(
            Stage(input.Requisitions.Where(r => r.ApprovedAt is not null).Select(r => Days(r.SubmittedAt, r.ApprovedAt!.Value))),
            Stage(input.Requisitions.Where(r => r.ApprovedAt is not null && r.OrderIssuedAt is not null)
                .Select(r => Days(r.ApprovedAt!.Value, r.OrderIssuedAt!.Value))),
            Stage(live.Where(o => o.Status is "Received" or "Closed" && input.LastReceiptTimes.ContainsKey(o.Id))
                .Select(o => Days(o.IssuedAt, input.LastReceiptTimes[o.Id]))));

        var isYearToDate = input.Today >= from && input.Today < to;
        return new SpendReportDto(input.FiscalYear, from, to, isYearToDate, input.Now, headline, months, suppliers,
            categories, costCentres, cycleTime, aging);
    }

    /// <summary>What an order is worth for spend: nothing if cancelled, what arrived if closed short.</summary>
    private static decimal Value(OrderFact o) => o.Lines.Sum(l => LineValue(l, o.Status));

    private static decimal LineValue(OrderLineFact l, string status) => status switch
    {
        "Cancelled" => 0,
        "Closed" => l.Received,
        _ => l.Ordered,
    };

    /// <summary>
    /// Whether an order arrived on time: true if received in full by the expected date, false if it was late or
    /// is now overdue, null if it isn't due yet (or was cancelled).
    /// </summary>
    private static bool? Delivery(OrderFact o, SpendReportInputs input)
    {
        var done = o.Status is "Received" or "Closed";
        if (done && input.LastReceiptTimes.TryGetValue(o.Id, out var last))
            return DateOnly.FromDateTime(last) <= o.ExpectedDelivery;
        if (done)
            return null; // closed without any receipt: nothing to measure
        return o.ExpectedDelivery < input.Today ? false : null;
    }

    private static IReadOnlyList<AgingBucketDto> Aging(IReadOnlyList<InvoiceFact> invoices, DateOnly today)
    {
        var unpaid = invoices.Where(i => i.Status is "OnHold" or "Matched" or "Approved").ToList();
        var approved = unpaid.Where(i => i.Status != "OnHold").ToList();
        int Overdue(InvoiceFact i) => today.DayNumber - i.DueDate.DayNumber;

        AgingBucketDto Bucket(string key, string label, IEnumerable<InvoiceFact> rows)
        {
            var list = rows.ToList();
            return new AgingBucketDto(key, label, list.Count, list.Sum(i => i.Total));
        }

        return
        [
            Bucket("on-hold", "On hold", unpaid.Where(i => i.Status == "OnHold")),
            Bucket("not-due", "Not yet due", approved.Where(i => Overdue(i) <= 0)),
            Bucket("overdue-30", "1–30 days overdue", approved.Where(i => Overdue(i) is > 0 and <= 30)),
            Bucket("overdue-60", "31–60 days overdue", approved.Where(i => Overdue(i) is > 30 and <= 60)),
            Bucket("overdue-older", "Over 60 days overdue", approved.Where(i => Overdue(i) > 60)),
        ];
    }

    private static StageTimeDto Stage(IEnumerable<decimal> days)
    {
        var list = days.ToList();
        return list.Count == 0
            ? new StageTimeDto(null, null, 0)
            : new StageTimeDto(decimal.Round(list.Average(), 1), decimal.Round(list.Max(), 1), list.Count);
    }

    private static decimal Days(DateTime from, DateTime to) => Math.Max(0, (decimal)(to - from).TotalDays);

    private static bool SameMonth(DateOnly date, DateOnly month) => date.Year == month.Year && date.Month == month.Month;
}
