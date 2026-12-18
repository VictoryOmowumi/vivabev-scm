using VivaBev.Catalogue.Contracts;
using VivaBev.Finance.Contracts;
using VivaBev.Identity.Contracts;
using VivaBev.Inventory.Contracts;
using VivaBev.Procurement.Contracts;
using VivaBev.Suppliers.Contracts;

namespace VivaBev.Reporting.Application;

/// <summary>Gathers facts from each module through its contracts, then builds the report.</summary>
internal sealed class SpendReportService(
    IProcurementFacts procurement,
    IReceiptFacts receipts,
    IFinanceFacts finance,
    ISupplierQueries suppliers,
    ICatalogueQueries catalogue,
    IOrganisationQueries organisation,
    TimeProvider clock) : ISpendReports
{
    public async Task<SpendReportDto> BuildAsync(int fiscalYear, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var (from, to) = SpendReportBuilder.PeriodOf(fiscalYear);
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var orders = await procurement.GetOrdersIssuedAsync(start, end, ct);
        var requisitions = await procurement.GetRequisitionsSubmittedAsync(start, end, ct);
        var lastReceipts = await receipts.GetLastReceiptTimesAsync(orders.Select(o => o.Id).ToList(), ct);
        var invoices = await finance.GetInvoicesAsync(from, to, ct);
        var budgets = await finance.GetBudgetsAsync(fiscalYear, ct);

        var supplierIds = orders.Select(o => o.SupplierId).Union(invoices.Select(i => i.SupplierId)).ToList();
        var supplierNames = await suppliers.GetNamesAsync(supplierIds, ct);
        var categoryIds = orders.SelectMany(o => o.Lines).Select(l => l.CategoryId).Distinct().ToList();
        var categories = (await catalogue.GetCategoriesAsync(categoryIds, ct)).ToDictionary(c => c.Id, c => (c.Code, c.Name));
        var costCentres = (await organisation.GetCostCentresAsync(ct))
            .ToDictionary(c => c.Id, c => (c.Code, c.Name, c.DepartmentCode));

        return SpendReportBuilder.Build(new SpendReportInputs(fiscalYear, DateOnly.FromDateTime(now), now, orders,
            requisitions, lastReceipts, invoices, budgets, supplierNames, categories, costCentres));
    }
}
