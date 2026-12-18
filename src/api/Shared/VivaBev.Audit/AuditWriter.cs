using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using VivaBev.Infrastructure.Persistence;

namespace VivaBev.Audit;

/// <summary>
/// Writes history on the request's shared connection, inside whatever transaction the change itself is using,
/// so the change and its history are saved together or not at all.
/// </summary>
internal sealed class AuditWriter(AuditDbContext audit) : IAuditWriter
{
    public async Task WriteAsync(DbContext source, IReadOnlyList<AuditChange> changes, Guid? userId, DateTime at,
        CancellationToken ct)
    {
        // An ambient (cross-module) transaction is picked up through the connection; a local one has to be passed
        var transaction = source.Database.CurrentTransaction;
        if (transaction is not null)
            await audit.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);

        try
        {
            audit.Entries.AddRange(changes.Select(c => AuditEntry.From(c, userId, at)));
            await audit.SaveChangesAsync(ct);
        }
        finally
        {
            audit.ChangeTracker.Clear();
            if (transaction is not null)
                await audit.Database.UseTransactionAsync(null, ct);
        }
    }
}
