using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VivaBev.Infrastructure.Persistence;

namespace VivaBev.Audit;

public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "audit";

    protected override string Schema => SchemaName;

    public DbSet<AuditEntry> Entries => Set<AuditEntry>();
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Module).HasMaxLength(30);
        builder.Property(e => e.EntityType).HasMaxLength(60);
        builder.Property(e => e.Part).HasMaxLength(60);
        builder.Property(e => e.Changes).HasColumnType("nvarchar(max)");
        builder.HasIndex(e => new { e.EntityType, e.EntityId, e.At });
    }
}
