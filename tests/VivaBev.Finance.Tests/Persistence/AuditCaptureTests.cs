using Microsoft.EntityFrameworkCore;
using VivaBev.Finance.Domain;
using VivaBev.Finance.Infrastructure;
using VivaBev.Infrastructure.Persistence;

namespace VivaBev.Finance.Tests.Persistence;

/// <summary>What the audit history records for a save. Uses the real model; nothing opens a database connection.</summary>
public class AuditCaptureTests
{
    private static readonly DateTime Now = new(2027, 3, 1, 9, 30, 0, DateTimeKind.Utc);

    private static FinanceDbContext NewContext() =>
        new(new DbContextOptionsBuilder<FinanceDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options);

    // As the interceptor does it: parts move their root first, then the changes are read
    private static List<AuditChange> Capture(DbContext db)
    {
        AggregateVersions.Touch(db);
        return AuditCapture.Capture(db);
    }

    [Fact]
    public void A_changed_field_is_recorded_from_and_to()
    {
        using var db = NewContext();
        var budget = new Budget(Guid.CreateVersion7(), 2027, 1_000_000m);
        db.Attach(budget);

        budget.SetAmount(1_250_000.50m);
        var change = Assert.Single(Capture(db));

        Assert.Equal("finance", change.Module);
        Assert.Equal(nameof(Budget), change.EntityType);
        Assert.Equal(budget.Id, change.EntityId);
        Assert.Null(change.Part);
        Assert.Equal(AuditAction.Updated, change.Action);
        var field = Assert.Single(change.Fields);
        Assert.Equal(new AuditFieldChange("Amount", "1000000", "1250000.5"), field);
    }

    [Fact]
    public void A_new_part_is_filed_under_its_aggregate_with_a_label()
    {
        using var db = NewContext();
        var budget = new Budget(Guid.CreateVersion7(), 2027, 1_000_000m);
        db.Attach(budget);

        budget.Commit("Requisition", Guid.CreateVersion7(), "REQ-2027-00007", 250_000m, Now);
        var change = Assert.Single(Capture(db)); // the budget itself only moved its version: no record for it

        Assert.Equal(nameof(Budget), change.EntityType);
        Assert.Equal(budget.Id, change.EntityId);
        Assert.Equal(nameof(BudgetCommitment), change.Part);
        Assert.Equal(budget.Commitments.Single().Id, change.PartId);
        Assert.Equal("REQ-2027-00007", change.PartLabel);
        Assert.Equal(AuditAction.Created, change.Action);
        Assert.Contains(change.Fields, f => f is { Field: "Amount", From: null, To: "250000" });
        Assert.Contains(change.Fields, f => f is { Field: "Status", To: "Open" });
    }

    [Fact]
    public void Bookkeeping_and_parent_links_are_left_out()
    {
        using var db = NewContext();
        var budget = new Budget(Guid.CreateVersion7(), 2027, 1_000_000m);
        db.Attach(budget);

        budget.Commit("Requisition", Guid.CreateVersion7(), "REQ-2027-00007", 250_000m, Now);
        var fields = Capture(db).SelectMany(c => c.Fields).Select(f => f.Field).ToList();

        Assert.DoesNotContain("Id", fields);
        Assert.DoesNotContain("BudgetId", fields);
        Assert.DoesNotContain("CreatedAt", fields);
        Assert.DoesNotContain("UpdatedAt", fields);
        Assert.DoesNotContain("RowVersion", fields);
    }

    [Fact]
    public void Nothing_changed_means_no_history()
    {
        using var db = NewContext();
        db.Attach(new Budget(Guid.CreateVersion7(), 2027, 1_000_000m));

        Assert.Empty(Capture(db));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(true, "Yes")]
    [InlineData(45, "45")]
    public void Values_are_written_the_same_whatever_the_culture(object? value, string? expected) =>
        Assert.Equal(expected, AuditCapture.Format(value));

    [Fact]
    public void Dates_and_amounts_are_invariant()
    {
        Assert.Equal("2027-03-01", AuditCapture.Format(new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal("2027-03-01T09:30:00Z", AuditCapture.Format(Now));
        Assert.Equal("1234.5", AuditCapture.Format(1234.50m));
        Assert.Equal("Open", AuditCapture.Format(CommitmentStatus.Open));
        Assert.Equal("Partially received", AuditCapture.Format(SampleStatus.PartiallyReceived));
    }

    private enum SampleStatus { PartiallyReceived }
}
