using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using VivaBev.Reporting.Application;
using VivaBev.Reporting.Endpoints;

namespace VivaBev.Reporting;

/// <summary>
/// Read-only reports across modules. It owns no data: it asks each module for facts through its contracts and
/// combines them, so no module's tables are read from outside it.
/// </summary>
public static class ReportingModule
{
    public static IServiceCollection AddReportingModule(this IServiceCollection services)
    {
        services.AddScoped<SpendReportService>();
        return services;
    }

    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder app)
    {
        ReportEndpoints.Map(app);
        return app;
    }
}
