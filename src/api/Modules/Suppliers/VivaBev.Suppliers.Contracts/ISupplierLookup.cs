namespace VivaBev.Suppliers.Contracts;

/// <summary>A supplier for assistants (Copilot): status, what it's approved to supply, and who to talk to.</summary>
public sealed record SupplierBrief(
    string Code, string Name, string Status, string? StatusReason, int PaymentTermsDays,
    IReadOnlyList<string> ApprovedCategories, IReadOnlyList<string> PendingCategories,
    string? PrimaryContact, string? PrimaryEmail, string? PrimaryPhone);

public interface ISupplierLookup
{
    /// <summary>
    /// Suppliers whose code or name contains the text, and (optionally) approved for a category whose code or
    /// name contains the category text. Anyone with suppliers.view may look; there's nothing row-level here.
    /// </summary>
    Task<IReadOnlyList<SupplierBrief>> FindAsync(string? text, string? category, int limit, CancellationToken ct = default);
}
