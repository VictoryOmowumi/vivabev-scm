using Microsoft.EntityFrameworkCore;
using VivaBev.Catalogue.Contracts;
using VivaBev.Suppliers.Contracts;
using VivaBev.Suppliers.Domain;
using VivaBev.Suppliers.Infrastructure;

namespace VivaBev.Suppliers.Application;

internal sealed class SupplierLookup(SuppliersDbContext db, ICatalogueQueries catalogue) : ISupplierLookup
{
    public async Task<IReadOnlyList<SupplierBrief>> FindAsync(string? text, string? category, int limit,
        CancellationToken ct = default)
    {
        var query = db.Suppliers.AsNoTracking().Include(s => s.Categories).Include(s => s.Contacts).AsQueryable();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim();
            query = query.Where(s => s.Code.Contains(t) || s.LegalName.Contains(t) || (s.TradingName != null && s.TradingName.Contains(t)));
        }
        var suppliers = await query.OrderBy(s => s.Code).Take(200).ToListAsync(ct);

        var categoryIds = suppliers.SelectMany(s => s.Categories).Select(c => c.CategoryId).Distinct().ToList();
        var categories = (await catalogue.GetCategoriesAsync(categoryIds, ct)).ToDictionary(c => c.Id);
        string Label(Guid id) => categories.TryGetValue(id, out var c) ? $"{c.Name} ({c.Code})" : "(unknown category)";

        return suppliers
            .Where(s => string.IsNullOrWhiteSpace(category) || s.Categories.Any(c =>
                c.Status == CategoryApprovalStatus.Approved &&
                Label(c.CategoryId).Contains(category.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Take(Math.Clamp(limit, 1, 50))
            .Select(s =>
            {
                var primary = s.Contacts.FirstOrDefault(c => c.IsPrimary) ?? s.Contacts.FirstOrDefault();
                return new SupplierBrief(s.Code, s.TradingName ?? s.LegalName, s.Status.ToString(), s.StatusReason,
                    s.PaymentTermsDays,
                    s.Categories.Where(c => c.Status == CategoryApprovalStatus.Approved).Select(c => Label(c.CategoryId)).ToList(),
                    s.Categories.Where(c => c.Status == CategoryApprovalStatus.Pending).Select(c => Label(c.CategoryId)).ToList(),
                    primary?.Name, primary?.Email, primary?.Phone);
            })
            .ToList();
    }
}
