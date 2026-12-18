using Microsoft.EntityFrameworkCore;
using VivaBev.Copilot.Domain;
using VivaBev.Infrastructure.Persistence;

namespace VivaBev.Copilot.Infrastructure;

public sealed class CopilotDbContext(DbContextOptions<CopilotDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "copilot";

    protected override string Schema => SchemaName;

    public DbSet<Conversation> Conversations => Set<Conversation>();
}
