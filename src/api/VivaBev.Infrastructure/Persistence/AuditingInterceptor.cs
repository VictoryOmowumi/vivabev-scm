using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using VivaBev.SharedKernel.Abstractions;
using VivaBev.SharedKernel.Domain;

namespace VivaBev.Infrastructure.Persistence;

/// <summary>
/// Before every save: moves aggregate versions, stamps who and when, and captures the history of [Audited]
/// aggregates. After the save: writes that history in the same transaction, so a change is never saved without it.
/// </summary>
public sealed class AuditingInterceptor(ICurrentUser currentUser, TimeProvider clock, IServiceProvider services)
    : SaveChangesInterceptor
{
    private sealed record Pending(List<AuditChange> Changes, Guid? UserId, DateTime At, IDbContextTransaction? OwnTransaction);

    // One interceptor serves every module context in the request; saves are one at a time
    private readonly Dictionary<DbContext, Pending> pending = new(ReferenceEqualityComparer.Instance);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context && Prepare(context) is { } audit)
            pending[context] = audit with
            {
                OwnTransaction = NeedsOwnTransaction(context) ? context.Database.BeginTransaction() : null
            };
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && Prepare(context) is { } audit)
            pending[context] = audit with
            {
                OwnTransaction = NeedsOwnTransaction(context)
                    ? await context.Database.BeginTransactionAsync(cancellationToken)
                    : null
            };
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        FinishAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await FinishAsync(eventData.Context, cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Abandon(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Abandon(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private Pending? Prepare(DbContext context)
    {
        AggregateVersions.Touch(context);

        var now = clock.GetUtcNow().UtcDateTime;
        var userId = currentUser.UserId;

        foreach (var entry in context.ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property(e => e.CreatedAt).CurrentValue = now;
                entry.Property(e => e.CreatedBy).CurrentValue = userId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(e => e.UpdatedAt).CurrentValue = now;
                entry.Property(e => e.UpdatedBy).CurrentValue = userId;
            }
        }

        // History is optional: a host without the audit module just doesn't keep it
        if (services.GetService<IAuditWriter>() is null)
            return null;

        var changes = AuditCapture.Capture(context);
        return changes.Count == 0 ? null : new Pending(changes, userId, now, null);
    }

    // EF commits its own transaction before SavedChanges runs, too early for the history to join it. Start one
    // ourselves when the save isn't already inside one (cross-module, a stock lock), and commit it once both are in.
    private static bool NeedsOwnTransaction(DbContext context) =>
        Transaction.Current is null && context.Database.CurrentTransaction is null;

    private async Task FinishAsync(DbContext? context, CancellationToken ct)
    {
        if (context is null || !pending.Remove(context, out var audit))
            return;

        try
        {
            await services.GetRequiredService<IAuditWriter>().WriteAsync(context, audit.Changes, audit.UserId, audit.At, ct);
            if (audit.OwnTransaction is not null)
                await audit.OwnTransaction.CommitAsync(ct);
        }
        finally
        {
            // Not committed (the history failed to save): disposing rolls the change back with it
            if (audit.OwnTransaction is not null)
                await audit.OwnTransaction.DisposeAsync();
        }
    }

    private void Abandon(DbContext? context)
    {
        if (context is not null && pending.Remove(context, out var audit))
            audit.OwnTransaction?.Dispose(); // rolls back
    }
}
