namespace VivaBev.SharedKernel.Security;

public static class Permissions
{
    /// <summary>The claim type that carries a permission on the signed-in user.</summary>
    public const string ClaimType = "permission";

    public static class Catalogue
    {
        public const string View = "catalogue.view";
        public const string Manage = "catalogue.manage";
    }

    public static class Suppliers
    {
        public const string View = "suppliers.view";
        public const string Manage = "suppliers.manage";
        public const string Approve = "suppliers.approve";
    }

    public static class Organisation
    {
        public const string View = "organisation.view";
        public const string Manage = "organisation.manage";
    }

    public static class Requisitions
    {
        public const string Create = "requisitions.create";                 // raise and edit your own
        public const string ViewDepartment = "requisitions.view-department"; // see your department's
        public const string ViewAll = "requisitions.view-all";              // see everyone's
    }

    public static class Sourcing
    {
        public const string View = "sourcing.view";     // see RFQs and quotations
        public const string Manage = "sourcing.manage"; // run RFQs: invite, record quotations, close
    }

    public static class PurchaseOrders
    {
        public const string View = "purchase-orders.view";     // see purchase orders
        public const string Manage = "purchase-orders.manage"; // raise, issue and cancel them
    }

    public static class Inventory
    {
        public const string View = "inventory.view";       // see receipts and stock
        public const string Receive = "inventory.receive"; // record goods received against purchase orders
        public const string RequestStock = "inventory.stock.request"; // ask the warehouse for stock it holds
        public const string IssueStock = "inventory.stock.issue";     // issue, reject or close stock requests
        public const string CountStock = "inventory.stock.count";     // run stock counts and post the differences
    }

    public static class Finance
    {
        public const string ViewBudgets = "finance.budgets.view";                      // every cost centre
        public const string ViewDepartmentBudgets = "finance.budgets.view-department"; // your department's, read-only
        public const string ManageBudgets = "finance.budgets.manage";
        public const string ViewInvoices = "finance.invoices.view";     // see supplier invoices and how they matched
        public const string ManageInvoices = "finance.invoices.manage"; // record, approve, reject and pay them
    }

    public static class Reports
    {
        public const string View = "reports.view"; // organisation-wide spend, supplier and budget reports
    }

    public static class Copilot
    {
        public const string Use = "copilot.use"; // ask Copilot; it only sees what you can see
    }

    public static readonly IReadOnlyList<string> All =
    [
        Catalogue.View, Catalogue.Manage,
        Suppliers.View, Suppliers.Manage, Suppliers.Approve,
        Organisation.View, Organisation.Manage,
        Requisitions.Create, Requisitions.ViewDepartment, Requisitions.ViewAll,
        Sourcing.View, Sourcing.Manage,
        PurchaseOrders.View, PurchaseOrders.Manage,
        Inventory.View, Inventory.Receive, Inventory.RequestStock, Inventory.IssueStock, Inventory.CountStock,
        Finance.ViewBudgets, Finance.ViewDepartmentBudgets, Finance.ManageBudgets,
        Finance.ViewInvoices, Finance.ManageInvoices,
        Reports.View,
        Copilot.Use,
    ];
}
