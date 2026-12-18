using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using VivaBev.SharedKernel.Domain;

namespace VivaBev.Infrastructure.Persistence;

public enum AuditAction { Created, Updated, Removed }

public sealed record AuditFieldChange(string Field, string? From, string? To);

/// <summary>One entity's change in one save, filed under the aggregate it belongs to.</summary>
/// <param name="Part">For a change to a part of the aggregate (a line, a contact): the part's type. Null for the root.</param>
/// <param name="PartLabel">Something a person recognises the part by, e.g. "Line 2" or a contact's name.</param>
public sealed record AuditChange(
    string Module, string EntityType, Guid EntityId,
    string? Part, Guid? PartId, string? PartLabel,
    AuditAction Action, IReadOnlyList<AuditFieldChange> Fields);

/// <summary>Saves captured changes in the same transaction as the change itself.</summary>
public interface IAuditWriter
{
    Task WriteAsync(DbContext source, IReadOnlyList<AuditChange> changes, Guid? userId, DateTime at, CancellationToken ct);
}

/// <summary>Reads what is about to be saved and turns changes to [Audited] aggregates into history records.</summary>
public static class AuditCapture
{
    // Bookkeeping every row has; the history already says who and when
    private static readonly HashSet<string> Skipped =
    [
        nameof(Entity.Id), nameof(AggregateRoot.RowVersion),
        nameof(AuditableEntity.CreatedAt), nameof(AuditableEntity.CreatedBy),
        nameof(AuditableEntity.UpdatedAt), nameof(AuditableEntity.UpdatedBy),
    ];

    // Properties a part is recognised by, in order of preference
    private static readonly string[] LabelProperties =
        ["LineNo", "LineNumber", "DocumentNumber", "Number", "FullName", "Name", "Description", "Code"];

    private const int MaxValueLength = 1000;

    public static List<AuditChange> Capture(DbContext context)
    {
        var entries = context.ChangeTracker.Entries().ToList();
        var module = context.Model.GetDefaultSchema() ?? context.GetType().Name;
        var changes = new List<AuditChange>();

        foreach (var entry in entries)
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            var root = AggregateVersions.RootOf(entry, entries);
            if (root is null || !root.Metadata.ClrType.IsDefined(typeof(AuditedAttribute), inherit: false))
                continue;

            var fields = FieldsOf(entry);
            if (entry.State == EntityState.Modified && fields.Count == 0)
                continue; // only bookkeeping moved (e.g. the root touched because a part changed)

            var action = entry.State switch
            {
                EntityState.Added => AuditAction.Created,
                EntityState.Deleted => AuditAction.Removed,
                _ => AuditAction.Updated,
            };

            var isRoot = ReferenceEquals(root.Entity, entry.Entity);
            changes.Add(new AuditChange(
                module, root.Metadata.ClrType.Name, IdOf(root) ?? Guid.Empty,
                isRoot ? null : entry.Metadata.ClrType.Name,
                isRoot ? null : IdOf(entry),
                isRoot ? null : LabelOf(entry),
                action, fields));
        }

        return changes;
    }

    private static List<AuditFieldChange> FieldsOf(EntityEntry entry)
    {
        var fields = new List<AuditFieldChange>();
        foreach (var property in entry.Properties)
        {
            var meta = property.Metadata;
            if (Skipped.Contains(meta.Name) || meta.IsShadowProperty() || meta.IsKey() || meta.IsForeignKey()
                || meta.IsConcurrencyToken || meta.PropertyInfo?.IsDefined(typeof(NotAuditedAttribute), true) == true)
                continue;

            switch (entry.State)
            {
                case EntityState.Added:
                    var added = Format(property.CurrentValue);
                    if (added is not null)
                        fields.Add(new AuditFieldChange(meta.Name, null, added));
                    break;

                case EntityState.Deleted:
                    var removed = Format(property.OriginalValue);
                    if (removed is not null)
                        fields.Add(new AuditFieldChange(meta.Name, removed, null));
                    break;

                case EntityState.Modified when property.IsModified:
                    var from = Format(property.OriginalValue);
                    var to = Format(property.CurrentValue);
                    if (from != to)
                        fields.Add(new AuditFieldChange(meta.Name, from, to));
                    break;
            }
        }

        return fields;
    }

    private static Guid? IdOf(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        return key is { Properties.Count: 1 } && entry.Property(key.Properties[0].Name).CurrentValue is Guid id
            ? id
            : null;
    }

    private static string? LabelOf(EntityEntry entry)
    {
        foreach (var name in LabelProperties)
        {
            if (entry.Metadata.FindProperty(name) is null)
                continue;
            var property = entry.Property(name);
            var value = Format(entry.State == EntityState.Deleted ? property.OriginalValue : property.CurrentValue);
            if (string.IsNullOrWhiteSpace(value))
                continue;
            return name is "LineNo" or "LineNumber" ? $"Line {value}" : Truncate(value, 200);
        }

        return null;
    }

    /// <summary>Values as invariant text, so history reads the same whatever the server's culture.</summary>
    public static string? Format(object? value) => value switch
    {
        null => null,
        string s => s.Length == 0 ? null : Truncate(s, MaxValueLength),
        DateTime d => d.ToString(d.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset d => d.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.####", CultureInfo.InvariantCulture),
        bool b => b ? "Yes" : "No",
        Enum e => Words(e.ToString()),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => Truncate(value.ToString() ?? string.Empty, MaxValueLength),
    };

    // Enum names read as words: "PendingApproval" -> "Pending approval"
    private static string Words(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
