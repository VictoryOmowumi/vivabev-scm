using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace VivaBev.Infrastructure.Persistence;

/// <summary>Every module's DbContext, so they can all be migrated at startup when a deployment asks for it.</summary>
public static class ModuleDatabases
{
    private sealed record Registered(Type ContextType);

    internal static void Register(IServiceCollection services, Type contextType) =>
        services.AddSingleton(new Registered(contextType));

    /// <summary>
    /// Applies any pending migrations to every module's schema, one module at a time, creating the database if it
    /// doesn't exist yet. For a single-instance deployment; with several instances, run migrations as a deploy step.
    /// </summary>
    public static async Task MigrateModuleDatabasesAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(ModuleDatabases));
        foreach (var registered in services.GetServices<Registered>())
        {
            await using var scope = services.CreateAsyncScope();
            var db = (DbContext)scope.ServiceProvider.GetRequiredService(registered.ContextType);
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (pending.Count == 0)
                continue;

            logger.LogInformation("Migrating {Context}: {Migrations}", registered.ContextType.Name, string.Join(", ", pending));
            await db.Database.MigrateAsync(ct);
        }
    }
}
