using Microsoft.EntityFrameworkCore;
using VivaBev.Finance.Domain;
using VivaBev.Finance.Infrastructure;
using VivaBev.Infrastructure.Persistence;

namespace VivaBev.Finance.Tests.Persistence;

/// <summary>
/// A change inside an aggregate must make its root's row update too, so its RowVersion is checked and moves.
/// Uses the real model; nothing here opens a database connection.
/// </summary>
public class AggregateVersionsTests
{
    private static readonly DateTime Now = new(2027, 3, 1, 9, 0, 0, DateTimeKind.Utc);

    private static FinanceDbContext NewContext() =>
        new(new DbContextOptionsBuilder<FinanceDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options);

    [Fact]
    public void Adding_a_commitment_marks_its_budget_changed()
    {
        using var db = NewContext();
        var budget = new Budget(Guid.CreateVersion7(), 2027, 1_000_000m);
        db.Attach(budget);

        budget.Commit("Requisition", Guid.CreateVersion7(), "REQ-2027-00001", 250_000m, Now);
        AggregateVersions.Touch(db);

        Assert.Equal(EntityState.Added, db.Entry(budget.Commitments.Single()).State);
        Assert.Equal(EntityState.Modified, db.Entry(budget).State);
        Assert.True(db.Entry(budget).Property(b => b.UpdatedAt).IsModified);
    }

    [Fact]
    public void Changing_a_commitment_marks_its_budget_changed()
    {
        using var db = NewContext();
        var budget = new Budget(Guid.CreateVersion7(), 2027, 1_000_000m);
        var documentId = Guid.CreateVersion7();
        budget.Commit("Requisition", documentId, "REQ-2027-00001", 250_000m, Now);
        db.Attach(budget);

        budget.Release("Requisition", documentId, Now);
        AggregateVersions.Touch(db);

        Assert.Equal(EntityState.Modified, db.Entry(budget.Commitments.Single()).State);
        Assert.Equal(EntityState.Modified, db.Entry(budget).State);
    }

    [Fact]
    public void Other_budgets_are_left_alone()
    {
        using var db = NewContext();
        var changed = new Budget(Guid.CreateVersion7(), 2027, 1_000_000m);
        var untouched = new Budget(Guid.CreateVersion7(), 2027, 500_000m);
        db.AttachRange(changed, untouched);

        changed.Commit("Requisition", Guid.CreateVersion7(), "REQ-2027-00001", 250_000m, Now);
        AggregateVersions.Touch(db);

        Assert.Equal(EntityState.Modified, db.Entry(changed).State);
        Assert.Equal(EntityState.Unchanged, db.Entry(untouched).State);
    }

    [Fact]
    public void Nothing_changed_means_nothing_touched()
    {
        using var db = NewContext();
        var budget = new Budget(Guid.CreateVersion7(), 2027, 1_000_000m);
        budget.Commit("Requisition", Guid.CreateVersion7(), "REQ-2027-00001", 250_000m, Now);
        db.Attach(budget);

        AggregateVersions.Touch(db);

        Assert.Equal(EntityState.Unchanged, db.Entry(budget).State);
    }
}
