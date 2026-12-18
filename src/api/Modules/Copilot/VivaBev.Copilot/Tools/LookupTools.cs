using VivaBev.Approvals.Contracts;
using VivaBev.Finance.Contracts;
using VivaBev.Inventory.Contracts;
using VivaBev.Procurement.Contracts;
using VivaBev.Reporting;
using VivaBev.SharedKernel.Security;
using VivaBev.SharedKernel.Time;
using VivaBev.Suppliers.Contracts;

namespace VivaBev.Copilot.Tools;

// The tools Copilot can call. Each one is a thin adapter over a module's read-only lookup contract.

internal sealed class FindRequisitionsTool(IProcurementLookup procurement) : CopilotTool
{
    public override string Name => "find_requisitions";
    public override string Description =>
        "List purchase requisitions the user may see (their own, their department's, or all, depending on their role), newest first. " +
        "Filter by status and/or text in the number or title.";
    public override string Covers => "requisitions";
    public override System.Text.Json.Nodes.JsonObject Parameters => Schema.Object(
        ("status", Schema.String("Only this status", "Draft", "PendingApproval", "Approved", "InSourcing", "Ordered", "Cancelled")),
        ("text", Schema.String("Text in the requisition number or title")),
        ("limit", Schema.Integer("How many, at most (default 15, max 50)")));

    public override string Describe(ToolArgs a) =>
        "Searched requisitions" + Filters(a.Text("status"), a.Text("text"));

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        await procurement.FindRequisitionsAsync(viewer, a.Text("status"), a.Text("text"), a.Number("limit") ?? 15, ct);

    internal static string Filters(params string?[] parts)
    {
        var given = parts.Where(p => p is not null).ToList();
        return given.Count == 0 ? "" : $" ({string.Join(", ", given)})";
    }
}

internal sealed class GetRequisitionTool(IProcurementLookup procurement) : CopilotTool
{
    public override string Name => "get_requisition";
    public override string Description =>
        "Full details of one requisition by number (e.g. REQ-2027-00012): lines, budget check, approval chain with " +
        "comments, rejection or cancellation reason, and its RFQ and purchase order if any.";
    public override string Covers => "requisition details and approval history";
    public override System.Text.Json.Nodes.JsonObject Parameters =>
        Schema.Object(("number", Schema.String("The requisition number, e.g. REQ-2027-00012"))).Required("number");

    public override string Describe(ToolArgs a) => $"Opened {a.Text("number") ?? "a requisition"}";

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        a.Text("number") is { } number
            ? (object?)await procurement.GetRequisitionAsync(viewer, number, ct) ?? NotFound(number)
            : Missing("number");

    internal static object NotFound(string what) =>
        new { result = $"{what} was not found, or this user can't see it." };

    internal static object Missing(string argument) => new { error = $"The '{argument}' argument is required." };
}

internal sealed class FindPurchaseOrdersTool(IProcurementLookup procurement) : CopilotTool
{
    public override string Name => "find_purchase_orders";
    public override string Description =>
        "List purchase orders, newest first, with supplier, total, expected delivery and how much has been received. " +
        "Filter by status and/or text (order number, supplier name, requisition number or item).";
    public override string Covers => "purchase orders and deliveries";
    public override bool IsAvailableTo(Viewer viewer) => viewer.Has(Permissions.PurchaseOrders.View);
    public override System.Text.Json.Nodes.JsonObject Parameters => Schema.Object(
        ("status", Schema.String("Only this status", "Draft", "Issued", "PartiallyReceived", "Received", "Closed", "Cancelled")),
        ("text", Schema.String("Text in the order number, supplier, requisition number or item")),
        ("limit", Schema.Integer("How many, at most (default 15, max 50)")));

    public override string Describe(ToolArgs a) =>
        "Searched purchase orders" + FindRequisitionsTool.Filters(a.Text("status"), a.Text("text"));

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        await procurement.FindPurchaseOrdersAsync(viewer, a.Text("status"), a.Text("text"), a.Number("limit") ?? 15, ct);
}

internal sealed class GetPurchaseOrderTool(IProcurementLookup procurement) : CopilotTool
{
    public override string Name => "get_purchase_order";
    public override string Description => "One purchase order by number (e.g. PO-2027-00003): lines ordered and received, terms, status.";
    public override string Covers => "purchase order details";
    public override bool IsAvailableTo(Viewer viewer) => viewer.Has(Permissions.PurchaseOrders.View);
    public override System.Text.Json.Nodes.JsonObject Parameters =>
        Schema.Object(("number", Schema.String("The purchase order number"))).Required("number");

    public override string Describe(ToolArgs a) => $"Opened {a.Text("number") ?? "a purchase order"}";

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        a.Text("number") is { } number
            ? (object?)await procurement.GetPurchaseOrderAsync(viewer, number, ct) ?? GetRequisitionTool.NotFound(number)
            : GetRequisitionTool.Missing("number");
}

internal sealed class FindRfqsTool(IProcurementLookup procurement) : CopilotTool
{
    public override string Name => "find_rfqs";
    public override string Description =>
        "List requests for quotation (RFQs), newest first: status, response deadline, number of quotations, lowest quote and the awarded supplier.";
    public override string Covers => "RFQs and quotations";
    public override bool IsAvailableTo(Viewer viewer) => viewer.Has(Permissions.Sourcing.View);
    public override System.Text.Json.Nodes.JsonObject Parameters => Schema.Object(
        ("status", Schema.String("Only this status", "Draft", "Published", "ResponsesClosed", "AwardPending", "Awarded", "Cancelled")),
        ("text", Schema.String("Text in the RFQ number or title")),
        ("limit", Schema.Integer("How many, at most (default 15, max 50)")));

    public override string Describe(ToolArgs a) => "Searched RFQs" + FindRequisitionsTool.Filters(a.Text("status"), a.Text("text"));

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        await procurement.FindRfqsAsync(viewer, a.Text("status"), a.Text("text"), a.Number("limit") ?? 15, ct);
}

internal sealed class GetBudgetsTool(IFinanceLookup finance, TimeProvider clock) : CopilotTool
{
    public override string Name => "get_budgets";
    public override string Description =>
        "Budgets by cost centre for a fiscal year: amount, committed (approved but not yet spent), spent, available, and " +
        "the total of requisitions still in approval. The fiscal year runs July to June and is named after the year it ends.";
    public override string Covers => "budgets";
    public override bool IsAvailableTo(Viewer viewer) =>
        viewer.Has(Permissions.Finance.ViewBudgets) || viewer.Has(Permissions.Finance.ViewDepartmentBudgets);
    public override System.Text.Json.Nodes.JsonObject Parameters => Schema.Object(
        ("fiscal_year", Schema.Integer("e.g. 2027 for July 2026 to June 2027; defaults to the current one")),
        ("cost_centre_code", Schema.String("One cost centre, e.g. CC-IT-OPS")));

    public override string Describe(ToolArgs a)
    {
        var costCentre = a.Text("cost_centre_code");
        var year = a.Number("fiscal_year");
        return "Checked budgets" + (costCentre is null ? "" : " for " + costCentre) + (year is null ? "" : $", FY{year}");
    }

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        await finance.GetBudgetsAsync(viewer, a.Number("fiscal_year") ?? FiscalCalendar.FiscalYearOf(clock.GetUtcNow().UtcDateTime),
            a.Text("cost_centre_code"), ct);
}

internal sealed class FindInvoicesTool(IFinanceLookup finance) : CopilotTool
{
    public override string Name => "find_invoices";
    public override string Description =>
        "Supplier invoices, newest first, with three-way match exceptions. Statuses: OnHold (didn't match), Matched and Approved " +
        "(ready to pay), Paid, Rejected. Filter by status and/or text (invoice number, supplier, purchase order).";
    public override string Covers => "supplier invoices and payments";
    public override bool IsAvailableTo(Viewer viewer) => viewer.Has(Permissions.Finance.ViewInvoices);
    public override System.Text.Json.Nodes.JsonObject Parameters => Schema.Object(
        ("status", Schema.String("Only this status", "OnHold", "Matched", "Approved", "Paid", "Rejected")),
        ("text", Schema.String("Text in the invoice number, supplier's invoice number, supplier or PO number")),
        ("limit", Schema.Integer("How many, at most (default 15, max 50)")));

    public override string Describe(ToolArgs a) => "Searched invoices" + FindRequisitionsTool.Filters(a.Text("status"), a.Text("text"));

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        await finance.FindInvoicesAsync(viewer, a.Text("status"), a.Text("text"), a.Number("limit") ?? 15, ct);
}

internal sealed class FindSuppliersTool(ISupplierLookup suppliers) : CopilotTool
{
    public override string Name => "find_suppliers";
    public override string Description =>
        "Suppliers with their status (Prospect, PendingApproval, Approved, Suspended, Blocked), approved and pending categories, " +
        "payment terms and primary contact. Filter by text in code or name, and/or a category they're approved for.";
    public override string Covers => "suppliers";
    public override bool IsAvailableTo(Viewer viewer) => viewer.Has(Permissions.Suppliers.View);
    public override System.Text.Json.Nodes.JsonObject Parameters => Schema.Object(
        ("text", Schema.String("Text in the supplier code or name")),
        ("category", Schema.String("A category they're approved for, by name or code, e.g. Packaging or CAT-PK")),
        ("limit", Schema.Integer("How many, at most (default 15, max 50)")));

    public override string Describe(ToolArgs a) => "Searched suppliers" + FindRequisitionsTool.Filters(a.Text("text"), a.Text("category"));

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        await suppliers.FindAsync(a.Text("text"), a.Text("category"), a.Number("limit") ?? 15, ct);
}

internal sealed class FindStockTool(IInventoryLookup inventory) : CopilotTool
{
    public override string Name => "find_stock";
    public override string Description =>
        "Stock on hand by site and item, with the quantity open stock requests are waiting for (reserved). " +
        "Filter by item text and/or site code (e.g. WH-01).";
    public override string Covers => "stock levels";
    public override bool IsAvailableTo(Viewer viewer) =>
        viewer.Has(Permissions.Inventory.View) || viewer.Has(Permissions.Inventory.RequestStock);
    public override System.Text.Json.Nodes.JsonObject Parameters => Schema.Object(
        ("text", Schema.String("Text in the item code or description")),
        ("site_code", Schema.String("A site code, e.g. WH-01")),
        ("limit", Schema.Integer("How many, at most (default 25, max 100)")));

    public override string Describe(ToolArgs a) => "Checked stock" + FindRequisitionsTool.Filters(a.Text("text"), a.Text("site_code"));

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        await inventory.FindStockAsync(viewer, a.Text("text"), a.Text("site_code"), a.Number("limit") ?? 25, ct);
}

internal sealed class MyApprovalsTool(IApprovals approvals) : CopilotTool
{
    public override string Name => "my_approvals";
    public override string Description =>
        "What is waiting for this user's approval right now (requisitions, sourcing awards), oldest first, with amount, " +
        "who asked, the step, and whether it's over budget.";
    public override string Covers => "their approval inbox";

    public override string Describe(ToolArgs a) => "Checked your approvals";

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct) =>
        (await approvals.GetInboxAsync(viewer.UserId, ct))
            .Select(t => new
            {
                t.DocumentType, t.DocumentNumber, t.Title, t.Amount, t.RequestedByName, t.RequestedAt,
                Step = $"{t.StepName} ({t.StepNumber} of {t.TotalSteps})", t.OverBudget,
            })
            .ToList();
}

internal sealed class SpendSummaryTool(ISpendReports reports, TimeProvider clock) : CopilotTool
{
    public override string Name => "spend_summary";
    public override string Description =>
        "Organisation-wide procurement and spend for a fiscal year: totals ordered, invoiced and paid, savings against estimates, " +
        "on-time delivery, cycle times, top suppliers and categories, budget use by cost centre, and unpaid invoices by age.";
    public override string Covers => "spend reports";
    public override bool IsAvailableTo(Viewer viewer) => viewer.Has(Permissions.Reports.View);
    public override System.Text.Json.Nodes.JsonObject Parameters =>
        Schema.Object(("fiscal_year", Schema.Integer("e.g. 2027; defaults to the current one")));

    public override string Describe(ToolArgs a) =>
        "Read the spend report" + (a.Number("fiscal_year") is int year ? $" for FY{year}" : "");

    public override async Task<object> RunAsync(Viewer viewer, ToolArgs a, CancellationToken ct)
    {
        var current = FiscalCalendar.FiscalYearOf(clock.GetUtcNow().UtcDateTime);
        var year = a.Number("fiscal_year") ?? current;
        if (year > current || year < current - 5)
            return new { error = $"Reports cover FY{current - 5} to FY{current}." };

        var r = await reports.BuildAsync(year, ct);
        // The months are left out: the headline and breakdowns answer nearly every question in far fewer tokens
        return new
        {
            r.FiscalYear, r.From, r.To, r.IsYearToDate, r.Headline,
            TopSuppliers = r.Suppliers.Take(5), r.Categories, r.CostCentres, r.CycleTime, r.Aging,
        };
    }
}
