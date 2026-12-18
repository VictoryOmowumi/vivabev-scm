using VivaBev.SharedKernel.Domain;

namespace VivaBev.Finance.Domain;

[Audited]
public sealed class Budget : AggregateRoot
{
    private readonly List<BudgetCommitment> _commitments = [];

    private Budget() { }

    public Budget(Guid costCentreId, int fiscalYear, decimal amount)
    {
        if (fiscalYear is < 2000 or > 2100)
            throw new DomainException("The fiscal year looks wrong.");

        CostCentreId = costCentreId;
        FiscalYear = fiscalYear;
        CurrencyCode = "NGN";
        SetAmount(amount);
    }

    public Guid CostCentreId { get; private set; }
    public int FiscalYear { get; private set; }
    public decimal Amount { get; private set; }
    public string CurrencyCode { get; private set; } = null!;

    public IReadOnlyCollection<BudgetCommitment> Commitments => _commitments.AsReadOnly();

    public decimal Committed => _commitments.Where(c => c.Status == CommitmentStatus.Open).Sum(c => c.Amount);
    public decimal Consumed => _commitments.Where(c => c.Status == CommitmentStatus.Consumed).Sum(c => c.Amount);
    public decimal Available => Amount - Committed - Consumed;

    public void SetAmount(decimal amount)
    {
        if (amount < 0)
            throw new DomainException("A budget cannot be negative.");
        Amount = amount;
    }

    public BudgetCommitment Commit(string documentType, Guid documentId, string documentNumber, decimal amount,
        DateTime now)
    {
        if (_commitments.Any(c => c.DocumentType == documentType && c.DocumentId == documentId
                                  && c.Status == CommitmentStatus.Open))
            throw new DomainException($"{documentNumber} already has an open commitment on this budget.");

        var commitment = new BudgetCommitment(Id, documentType, documentId, documentNumber, amount, now);
        _commitments.Add(commitment);
        return commitment;
    }

    /// <summary>
    /// Records spend: an approved invoice moves its amount out of the order's open commitment (as far as it goes)
    /// and into a consumed line of its own. Spend beyond the commitment is still recorded, so overspend shows.
    /// </summary>
    public BudgetCommitment Consume(string commitmentType, Guid commitmentDocumentId, string consumerType,
        Guid consumerDocumentId, string consumerNumber, decimal amount, DateTime now)
    {
        if (amount <= 0)
            throw new DomainException("Spend must be greater than zero.");

        _commitments.SingleOrDefault(c => c.DocumentType == commitmentType && c.DocumentId == commitmentDocumentId
                                          && c.Status == CommitmentStatus.Open)
            ?.Reduce(amount, now);

        var consumed = new BudgetCommitment(Id, consumerType, consumerDocumentId, consumerNumber, amount, now);
        consumed.MarkConsumed(now);
        _commitments.Add(consumed);
        return consumed;
    }

    /// <summary>Gives part of a document's open commitment back. Returns false if it had none.</summary>
    public bool Reduce(string documentType, Guid documentId, decimal amount, DateTime now)
    {
        if (amount <= 0)
            throw new DomainException("The amount to give back must be greater than zero.");

        var commitment = _commitments.SingleOrDefault(c =>
            c.DocumentType == documentType && c.DocumentId == documentId && c.Status == CommitmentStatus.Open);
        commitment?.Reduce(amount, now);
        return commitment is not null;
    }

    /// <summary>Releases the document's open commitment. Returns false if it had none.</summary>
    public bool Release(string documentType, Guid documentId, DateTime now)
    {
        var commitment = _commitments.SingleOrDefault(c =>
            c.DocumentType == documentType && c.DocumentId == documentId && c.Status == CommitmentStatus.Open);

        if (commitment is null)
            return false;

        commitment.Release(now);
        return true;
    }
}
