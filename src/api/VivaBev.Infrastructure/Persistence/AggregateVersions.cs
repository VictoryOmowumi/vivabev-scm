using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using VivaBev.SharedKernel.Domain;

namespace VivaBev.Infrastructure.Persistence;

/// <summary>
/// Makes a change anywhere inside an aggregate move its root's RowVersion.
/// </summary>
/// <remarks>
/// SQL Server only bumps a rowversion when its own row is updated. Adding a quotation to an RFQ, a commitment to a
/// budget or a line to anything inserts child rows and can leave the root row untouched, so two people changing the
/// same aggregate at once would both succeed. Marking the root as changed makes EF update it with
/// <c>WHERE RowVersion = @original</c>: the second save fails with a concurrency error (409) instead of slipping through.
/// </remarks>
public static class AggregateVersions
{
    public static void Touch(DbContext context)
    {
        var entries = context.ChangeTracker.Entries().ToList(); // also detects changes
        var changed = entries.Where(e => e.Entity is not AggregateRoot
                                         && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();
        if (changed.Count == 0)
            return;

        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var entry in changed)
            TouchRootsOf(entry, entries, seen, depth: 0);
    }

    private static void TouchRootsOf(EntityEntry entry, IReadOnlyList<EntityEntry> entries, HashSet<object> seen, int depth)
    {
        if (depth > 8)
            return;

        // Only parent links the parent itself navigates (its lines, its quotations) or owns: those are the
        // aggregate's own parts. A plain reference to another aggregate is left alone.
        foreach (var fk in entry.Metadata.GetForeignKeys().Where(f => f.PrincipalToDependent is not null || f.IsOwnership))
        {
            var parent = FindParent(entry, fk, entries);
            if (parent is null || !seen.Add(parent.Entity))
                continue;

            if (parent.Entity is AggregateRoot)
            {
                // The auditing stamp then sets UpdatedAt, and EF checks and bumps the RowVersion on save
                if (parent.State == EntityState.Unchanged)
                    parent.Property(nameof(AuditableEntity.UpdatedAt)).IsModified = true;
            }
            else
            {
                TouchRootsOf(parent, entries, seen, depth + 1);
            }
        }
    }

    /// <summary>
    /// The aggregate root <paramref name="entry"/> belongs to, if it's tracked: itself for a root, otherwise the root
    /// reached through the parents that own it. Null for an entity that isn't part of a tracked aggregate.
    /// </summary>
    public static EntityEntry? RootOf(EntityEntry entry, IReadOnlyList<EntityEntry> entries)
    {
        var current = entry;
        for (var depth = 0; depth <= 8; depth++)
        {
            if (current.Entity is AggregateRoot)
                return current;

            var parent = current.Metadata.GetForeignKeys()
                .Where(f => f.PrincipalToDependent is not null || f.IsOwnership)
                .Select(f => FindParent(current, f, entries))
                .FirstOrDefault(p => p is not null);
            if (parent is null)
                return null;
            current = parent;
        }

        return null;
    }

    private static EntityEntry? FindParent(EntityEntry child, IForeignKey fk, IReadOnlyList<EntityEntry> entries)
    {
        var useOriginal = child.State == EntityState.Deleted;
        var values = fk.Properties
            .Select(p => useOriginal ? child.Property(p.Name).OriginalValue : child.Property(p.Name).CurrentValue)
            .ToArray();
        if (values.Any(v => v is null))
            return null;

        foreach (var candidate in entries)
        {
            if (!fk.PrincipalEntityType.IsAssignableFrom(candidate.Metadata))
                continue;

            var matches = true;
            for (var i = 0; i < values.Length && matches; i++)
                matches = Equals(candidate.Property(fk.PrincipalKey.Properties[i].Name).CurrentValue, values[i]);
            if (matches)
                return candidate;
        }

        return null;
    }
}
