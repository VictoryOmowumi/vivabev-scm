using VivaBev.Finance.Contracts;
using VivaBev.Procurement.Contracts;
using VivaBev.Reporting.Application;

namespace VivaBev.Reporting.Tests;

public class SpendReportBuilderTests
{
    private const int Year = 2027; // 1 July 2026 to 30 June 2027
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private static readonly Guid Sterling = Guid.NewGuid();
    private static readonly Guid Ajah = Guid.NewGuid();
    private static readonly Guid It = Guid.NewGuid();
    private static readonly Guid Packaging = Guid.NewGuid();
    private static readonly Guid CcIt = Guid.NewGuid();
    private static readonly Guid CcOps = Guid.NewGuid();

    private static OrderFact Order(string status, Guid supplier, DateTime issued, DateOnly expected, params OrderLineFact[] lines) =>
        new(Guid.NewGuid(), $"PO-{Guid.NewGuid():N}"[..10], status, supplier, issued, expected, lines);

    private static OrderLineFact Line(decimal ordered, decimal received, decimal estimated, Guid? category = null, Guid? costCentre = null) =>
        new(costCentre ?? CcIt, category ?? It, ordered, received, estimated);

    private static InvoiceFact Invoice(string status, Guid supplier, DateOnly date, DateOnly due, decimal subtotal, DateOnly? paidOn = null) =>
        new(Guid.NewGuid(), "INV", status, supplier, Guid.NewGuid(), date, due, subtotal, subtotal * 1.075m, paidOn);

    private static SpendReportDto Build(
        IReadOnlyList<OrderFact>? orders = null,
        IReadOnlyList<RequisitionFact>? requisitions = null,
        IReadOnlyDictionary<Guid, DateTime>? receipts = null,
        IReadOnlyList<InvoiceFact>? invoices = null,
        IReadOnlyList<BudgetFact>? budgets = null) =>
        SpendReportBuilder.Build(new SpendReportInputs(Year, Today, Now,
            orders ?? [], requisitions ?? [], receipts ?? new Dictionary<Guid, DateTime>(), invoices ?? [], budgets ?? [],
            new Dictionary<Guid, string> { [Sterling] = "Sterling Data Systems", [Ajah] = "Ajah Plastics" },
            new Dictionary<Guid, (string, string)> { [It] = ("CAT-IT", "IT hardware"), [Packaging] = ("CAT-PK", "Packaging") },
            new Dictionary<Guid, (string, string, string)> { [CcIt] = ("CC-IT-OPS", "IT operations", "IT"), [CcOps] = ("CC-OPS", "Operations", "OPS") }));

    [Fact]
    public void Cancelled_orders_count_nothing_and_closed_ones_count_what_arrived()
    {
        var report = Build(orders:
        [
            Order("Issued", Sterling, Now.AddDays(-10), Today.AddDays(5), Line(1_000_000, 0, 1_200_000)),
            Order("Cancelled", Sterling, Now.AddDays(-9), Today.AddDays(5), Line(500_000, 0, 500_000)),
            Order("Closed", Ajah, Now.AddDays(-30), Today.AddDays(-20), Line(300_000, 200_000, 300_000, Packaging, CcOps)),
        ]);

        Assert.Equal(1_200_000, report.Headline.Ordered);
        Assert.Equal(2, report.Headline.OrdersIssued);
        Assert.Equal(200_000, report.Headline.Savings); // estimate 1.5m vs ordered 1.3m on the live orders
        Assert.Equal(13.3m, report.Headline.SavingsPercent);
        Assert.Equal(200_000, report.Categories.Single(c => c.Code == "CAT-PK").Ordered);
        Assert.Equal(200_000, report.CostCentres.Single(c => c.Code == "CC-OPS").Ordered);
    }

    [Fact]
    public void Months_cover_the_whole_fiscal_year_from_July()
    {
        var report = Build(
            orders: [Order("Issued", Sterling, new DateTime(2026, 11, 3, 9, 0, 0, DateTimeKind.Utc), Today, Line(400, 0, 400))],
            invoices: [Invoice("Paid", Sterling, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), 400, new DateOnly(2026, 12, 10))]);

        Assert.Equal(12, report.Months.Count);
        Assert.Equal(new DateOnly(2026, 7, 1), report.Months[0].Month);
        Assert.Equal(new DateOnly(2027, 6, 1), report.Months[^1].Month);
        Assert.Equal(400, report.Months.Single(m => m.Month.Month == 11).Ordered);
        Assert.Equal(400, report.Months.Single(m => m.Month.Month == 12).Invoiced);
        Assert.Equal(430, report.Headline.Paid);
        Assert.True(report.IsYearToDate);
    }

    [Fact]
    public void On_time_means_received_in_full_by_the_expected_date_and_overdue_open_orders_count_as_late()
    {
        var early = Order("Received", Sterling, Now.AddDays(-20), Today.AddDays(-5), Line(1, 1, 1));
        var late = Order("Received", Sterling, Now.AddDays(-20), Today.AddDays(-10), Line(1, 1, 1));
        var overdue = Order("Issued", Ajah, Now.AddDays(-20), Today.AddDays(-1), Line(1, 0, 1));
        var notDue = Order("Issued", Ajah, Now.AddDays(-2), Today.AddDays(7), Line(1, 0, 1));

        var report = Build(orders: [early, late, overdue, notDue], receipts: new Dictionary<Guid, DateTime>
        {
            [early.Id] = Now.AddDays(-6),
            [late.Id] = Now.AddDays(-3),
        });

        Assert.Equal(3, report.Headline.DeliveriesMeasured);
        Assert.Equal(33.3m, report.Headline.OnTimePercent);
        var sterling = report.Suppliers.Single(s => s.SupplierId == Sterling);
        Assert.Equal((1, 1), (sterling.OnTime, sterling.Late));
        Assert.Equal((0, 1), (report.Suppliers.Single(s => s.SupplierId == Ajah).OnTime, report.Suppliers.Single(s => s.SupplierId == Ajah).Late));
    }

    [Fact]
    public void Suppliers_beyond_the_top_ones_are_added_up_in_one_row()
    {
        var orders = Enumerable.Range(1, SpendReportBuilder.TopSuppliers + 2)
            .Select(k => Order("Issued", Guid.NewGuid(), Now.AddDays(-k), Today.AddDays(30), Line(k * 100, 0, k * 100)))
            .ToList();

        var report = Build(orders: orders);

        Assert.Equal(SpendReportBuilder.TopSuppliers + 1, report.Suppliers.Count);
        var others = report.Suppliers[^1];
        Assert.Null(others.SupplierId);
        Assert.Equal("2 other suppliers", others.Name);
        Assert.Equal(300, others.Ordered); // the two smallest: 100 + 200
    }

    [Fact]
    public void Aging_buckets_unpaid_invoices_by_days_past_due()
    {
        var report = Build(invoices:
        [
            Invoice("OnHold", Sterling, Today.AddDays(-5), Today.AddDays(25), 1000),
            Invoice("Matched", Sterling, Today.AddDays(-5), Today.AddDays(25), 1000),
            Invoice("Approved", Ajah, Today.AddDays(-50), Today.AddDays(-20), 1000),
            Invoice("Matched", Ajah, Today.AddDays(-80), Today.AddDays(-50), 1000),
            Invoice("Matched", Ajah, Today.AddDays(-120), Today.AddDays(-90), 1000),
            Invoice("Paid", Ajah, Today.AddDays(-60), Today.AddDays(-30), 1000, Today.AddDays(-31)),
        ]);

        int Count(string key) => report.Aging.Single(a => a.Key == key).Count;
        Assert.Equal((1, 1, 1, 1, 1), (Count("on-hold"), Count("not-due"), Count("overdue-30"), Count("overdue-60"), Count("overdue-older")));
        Assert.Equal(1075, report.Headline.OnHoldValue);
        Assert.Equal(3225, report.Headline.OverdueValue);
    }

    [Fact]
    public void Cycle_time_follows_requisitions_through_approval_to_order()
    {
        var submitted = Now.AddDays(-20);
        var report = Build(requisitions:
        [
            new RequisitionFact(Guid.NewGuid(), "REQ-1", "Ordered", Guid.NewGuid(), CcIt, 100, submitted, submitted.AddDays(2), submitted.AddDays(6)),
            new RequisitionFact(Guid.NewGuid(), "REQ-2", "Approved", Guid.NewGuid(), CcIt, 100, submitted, submitted.AddDays(4), null),
            new RequisitionFact(Guid.NewGuid(), "REQ-3", "PendingApproval", Guid.NewGuid(), CcIt, 100, submitted, null, null),
        ]);

        Assert.Equal(3m, report.CycleTime.SubmitToApprove.AverageDays);
        Assert.Equal(2, report.CycleTime.SubmitToApprove.Count);
        Assert.Equal(4m, report.CycleTime.ApproveToOrder.AverageDays);
        Assert.Equal(6m, report.Headline.AverageCycleDays);
        Assert.Equal(0, report.CycleTime.OrderToReceipt.Count);
    }

    [Fact]
    public void Cost_centres_include_budgets_and_any_that_ordered_without_one()
    {
        var report = Build(
            orders: [Order("Issued", Sterling, Now.AddDays(-1), Today, Line(250, 0, 250, costCentre: CcOps))],
            budgets: [new BudgetFact(CcIt, 10_000, 2_000, 3_000)]);

        var it = report.CostCentres.Single(c => c.CostCentreId == CcIt);
        Assert.Equal(5_000, it.Available);
        var ops = report.CostCentres.Single(c => c.CostCentreId == CcOps);
        Assert.Equal((0m, 250m), (ops.Budget, ops.Ordered));
        Assert.Equal(10_000, report.Headline.Budget);
    }
}
