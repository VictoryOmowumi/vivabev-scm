using Microsoft.EntityFrameworkCore;
using VivaBev.Identity.Contracts;

namespace VivaBev.Audit;

public sealed record AuditFieldDto(string Field, string? From, string? To);

/// <param name="Part">Null when the record itself changed; otherwise what part of it (e.g. "PurchaseOrderLine").</param>
public sealed record AuditRecordDto(
    Guid Id, DateTime At, Guid? UserId, string UserName, string Action,
    string? Part, string? PartLabel, IReadOnlyList<AuditFieldDto> Changes);

/// <summary>Reads an aggregate's history. Callers check the person may see the aggregate first.</summary>
public interface IAuditTrail
{
    /// <summary>Newest first, at most <paramref name="take"/> changes.</summary>
    Task<IReadOnlyList<AuditRecordDto>> GetHistoryAsync<TAggregate>(Guid id, CancellationToken ct, int take = 200);
}

internal sealed class AuditTrail(AuditDbContext db, IUserDirectory users) : IAuditTrail
{
    public async Task<IReadOnlyList<AuditRecordDto>> GetHistoryAsync<TAggregate>(Guid id, CancellationToken ct, int take = 200)
    {
        var type = typeof(TAggregate).Name;
        var entries = await db.Entries.AsNoTracking()
            .Where(e => e.EntityType == type && e.EntityId == id)
            .OrderByDescending(e => e.At).ThenByDescending(e => e.Id)
            .Take(Math.Clamp(take, 1, 500))
            .ToListAsync(ct);

        var userIds = entries.Where(e => e.UserId is not null).Select(e => e.UserId!.Value).Distinct().ToList();
        IReadOnlyDictionary<Guid, UserSummaryDto> names = userIds.Count == 0
            ? new Dictionary<Guid, UserSummaryDto>()
            : await users.GetUsersAsync(userIds, ct);

        return entries.Select(e => new AuditRecordDto(
                e.Id, e.At, e.UserId,
                e.UserId is { } u ? names.GetValueOrDefault(u)?.DisplayName ?? "(unknown user)" : "System",
                e.Action.ToString(), e.Part, e.PartLabel,
                e.ReadChanges().Select(c => new AuditFieldDto(c.Field, c.From, c.To)).ToList()))
            .ToList();
    }
}
