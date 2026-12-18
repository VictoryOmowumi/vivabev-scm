namespace VivaBev.SharedKernel.Security;

/// <summary>
/// Who is asking, for read-only lookups that filter by the asker's rights (Copilot uses these). Modules decide
/// what a viewer may see from these permissions, the same way their own endpoints do.
/// </summary>
public sealed record Viewer(Guid UserId, Guid DepartmentId, IReadOnlySet<string> Permissions)
{
    public bool Has(string permission) => Permissions.Contains(permission);
}
