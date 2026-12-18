using VivaBev.SharedKernel.Domain;

namespace VivaBev.Procurement.Domain.Requisitions;

[Audited]
public sealed class Requisition : AggregateRoot
{
    public const string ApprovalDocumentType = "Requisition";

    private readonly List<RequisitionLine> _lines = [];

    private Requisition() { }

    public Requisition(string number, string title, string justification, Guid requesterId, Guid departmentId,
        Guid costCentreId, Guid deliverToSiteId, DateOnly requiredBy, DateOnly today)
    {
        if (requiredBy < today)
            throw new DomainException("The required-by date cannot be in the past.");

        Number = Guard.Code(number, nameof(number), 20);
        Title = Guard.Required(title, nameof(title), 200);
        Justification = Guard.Required(justification, nameof(justification), 1000);
        RequesterId = requesterId;
        DepartmentId = departmentId;
        CostCentreId = costCentreId;
        DeliverToSiteId = deliverToSiteId;
        RequiredBy = requiredBy;
        CurrencyCode = "NGN";
        Status = RequisitionStatus.Draft;
    }

    public string Number { get; private set; } = null!;
    public string Title { get; private set; } = null!;
    public string Justification { get; private set; } = null!;
    public Guid RequesterId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid CostCentreId { get; private set; }
    public Guid DeliverToSiteId { get; private set; }
    public DateOnly RequiredBy { get; private set; }
    public string CurrencyCode { get; private set; } = null!;
    public decimal EstimatedTotal { get; private set; }
    public RequisitionStatus Status { get; private set; }
    public DateTime? SubmittedAt { get; private set; }
    public string? CancellationReason { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public string? RejectionReason { get; private set; }
    public BudgetStatus BudgetStatus { get; private set; } = BudgetStatus.NotChecked;
    public int? BudgetFiscalYear { get; private set; }
    public decimal? BudgetAvailableAtSubmit { get; private set; }

    public IReadOnlyCollection<RequisitionLine> Lines => _lines.AsReadOnly();

    /// <summary>Changes what a draft is for, where it goes and when it's needed.</summary>
    public void UpdateDetails(string title, string justification, Guid costCentreId, Guid deliverToSiteId,
        DateOnly requiredBy, DateOnly today)
    {
        EnsureDraft("edit");
        if (requiredBy < today)
            throw new DomainException("The required-by date cannot be in the past.");

        Title = Guard.Required(title, nameof(title), 200);
        Justification = Guard.Required(justification, nameof(justification), 1000);
        CostCentreId = costCentreId;
        DeliverToSiteId = deliverToSiteId;
        RequiredBy = requiredBy;
    }

    public RequisitionLine AddLine(LineType lineType, Guid? itemId, string? itemCode, string description,
        Guid categoryId, decimal quantity, string uomCode, decimal estimatedUnitPrice)
    {
        EnsureDraft("add lines to");

        var lineNo = _lines.Count == 0 ? 1 : _lines.Max(l => l.LineNo) + 1;
        var line = new RequisitionLine(Id, lineNo, lineType, itemId, itemCode, description, categoryId,
            quantity, uomCode, estimatedUnitPrice);

        _lines.Add(line);
        RecalculateTotal();
        return line;
    }

    public void RemoveLine(int lineNo)
    {
        EnsureDraft("remove lines from");

        var line = _lines.SingleOrDefault(l => l.LineNo == lineNo)
            ?? throw new DomainException($"Line {lineNo} does not exist.");

        _lines.Remove(line);
        RecalculateTotal();
    }

    public void RecordBudgetCheck(int fiscalYear, decimal available, bool isOverBudget)
    {
        EnsureDraft("record a budget check on");
        BudgetFiscalYear = fiscalYear;
        BudgetAvailableAtSubmit = available;
        BudgetStatus = isOverBudget ? BudgetStatus.OverBudget : BudgetStatus.WithinBudget;
    }

    public void Submit(DateTime now)
    {
        EnsureDraft("submit");

        if (_lines.Count == 0)
            throw new DomainException("Add at least one line before submitting.");
        if (RequiredBy < DateOnly.FromDateTime(now))
            throw new DomainException("The required-by date has passed.");

        Status = RequisitionStatus.PendingApproval;
        SubmittedAt = now;
        RejectionReason = null;
    }

    public void MarkApproved(DateTime now)
    {
        RequirePendingApproval("approve");
        Status = RequisitionStatus.Approved;
        ApprovedAt = now;
    }

    public void MarkRejected(string reason)
    {
        RequirePendingApproval("reject");
        Status = RequisitionStatus.Draft;
        SubmittedAt = null;
        RejectionReason = Guard.Required(reason, nameof(reason), 500);
    }

    private void RequirePendingApproval(string action)
    {
        if (Status != RequisitionStatus.PendingApproval)
            throw new DomainException($"Cannot {action} a requisition that is {Status}.");
    }

    /// <summary>Procurement has put it on an RFQ.</summary>
    public void MarkInSourcing()
    {
        if (Status != RequisitionStatus.Approved)
            throw new DomainException($"Only an approved requisition can be sourced; {Number} is {Status}.");
        Status = RequisitionStatus.InSourcing;
    }

    /// <summary>Taken off an RFQ, or the RFQ was cancelled: it waits for sourcing again.</summary>
    public void ReturnFromSourcing()
    {
        if (Status != RequisitionStatus.InSourcing)
            throw new DomainException($"{Number} is not in sourcing.");
        Status = RequisitionStatus.Approved;
    }

    /// <summary>Its awarded lines went out on an issued purchase order.</summary>
    public void MarkOrdered()
    {
        if (Status != RequisitionStatus.InSourcing)
            throw new DomainException($"Only a requisition in sourcing can be ordered; {Number} is {Status}.");
        Status = RequisitionStatus.Ordered;
    }

    /// <summary>Its purchase order was cancelled before anything arrived: it waits for sourcing again.</summary>
    public void ReturnFromCancelledOrder()
    {
        if (Status != RequisitionStatus.Ordered)
            throw new DomainException($"Only an ordered requisition can go back for sourcing; {Number} is {Status}.");
        Status = RequisitionStatus.Approved;
    }

    /// <summary>Its purchase order was cancelled and the need has gone too.</summary>
    public void CancelWithOrder(string reason)
    {
        if (Status != RequisitionStatus.Ordered)
            throw new DomainException($"{Number} is {Status}, not ordered.");
        CancellationReason = Guard.Required(reason, nameof(reason), 500);
        Status = RequisitionStatus.Cancelled;
    }

    public void Cancel(string reason)
    {
        if (Status == RequisitionStatus.Cancelled)
            throw new DomainException("This requisition is already cancelled.");
        if (Status == RequisitionStatus.InSourcing)
            throw new DomainException("This requisition is on an RFQ. Ask Procurement to take it off first.");
        if (Status == RequisitionStatus.Ordered)
            throw new DomainException("This requisition is on a purchase order and can't be cancelled here.");

        CancellationReason = Guard.Required(reason, nameof(reason), 500);
        Status = RequisitionStatus.Cancelled;
    }

    private void EnsureDraft(string action)
    {
        if (Status != RequisitionStatus.Draft)
            throw new DomainException($"Cannot {action} a requisition that is {Status}.");
    }

    private void RecalculateTotal() => EstimatedTotal = _lines.Sum(l => l.LineTotal);
}
