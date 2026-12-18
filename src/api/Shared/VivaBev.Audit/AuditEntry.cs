using System.Text.Json;
using VivaBev.Infrastructure.Persistence;
using VivaBev.SharedKernel.Domain;

namespace VivaBev.Audit;

/// <summary>One change to one entity in one save. Written once, never changed.</summary>
public sealed class AuditEntry : Entity
{
    private AuditEntry() { }

    public string Module { get; private set; } = null!;
    public string EntityType { get; private set; } = null!;
    public Guid EntityId { get; private set; }
    public string? Part { get; private set; }
    public Guid? PartId { get; private set; }
    public string? PartLabel { get; private set; }
    public AuditAction Action { get; private set; }
    /// <summary>The fields that changed, as JSON: [{"field":"PaymentTermsDays","from":"30","to":"45"}].</summary>
    public string Changes { get; private set; } = "[]";
    public Guid? UserId { get; private set; }
    public DateTime At { get; private set; }

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static AuditEntry From(AuditChange change, Guid? userId, DateTime at) => new()
    {
        Module = change.Module,
        EntityType = change.EntityType,
        EntityId = change.EntityId,
        Part = change.Part,
        PartId = change.PartId,
        PartLabel = change.PartLabel,
        Action = change.Action,
        Changes = JsonSerializer.Serialize(change.Fields, Json),
        UserId = userId,
        At = at,
    };

    internal IReadOnlyList<AuditFieldChange> ReadChanges() =>
        JsonSerializer.Deserialize<List<AuditFieldChange>>(Changes, Json) ?? [];
}
