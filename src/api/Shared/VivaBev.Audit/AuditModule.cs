using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VivaBev.Infrastructure.Persistence;

namespace VivaBev.Audit;

public static class AuditModule
{
    /// <summary>
    /// Keeps field-by-field history of every aggregate marked [Audited], written with the change it describes.
    /// </summary>
    public static IServiceCollection AddAuditTrail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AuditDbContext>(configuration, AuditDbContext.SchemaName, audited: false);
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<IAuditTrail, AuditTrail>();
        return services;
    }
}
