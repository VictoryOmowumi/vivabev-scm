using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VivaBev.Copilot.Application;
using VivaBev.Copilot.Endpoints;
using VivaBev.Copilot.Models;
using VivaBev.Copilot.Tools;
using VivaBev.Copilot.Infrastructure;
using VivaBev.Infrastructure.Persistence;

namespace VivaBev.Copilot;

/// <summary>
/// The assistant. It owns only people's conversations with it: its tools call each module's read-only lookups as the person asking, and the
/// model behind it is any OpenAI-compatible provider, tried in the configured order (main first, then fallbacks).
/// </summary>
public static class CopilotModule
{
    public static IServiceCollection AddCopilotModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CopilotDbContext>(configuration, CopilotDbContext.SchemaName);
        services.Configure<CopilotOptions>(configuration.GetSection(CopilotOptions.Section));
        services.AddHttpClient<ChatModelClient>(http => http.Timeout = TimeSpan.FromMinutes(2)); // per-provider timeouts are tighter
        services.AddScoped<ModelRouter>();
        services.AddSingleton<CopilotRateLimiter>();
        services.AddScoped<CopilotService>();
        services.AddScoped<ConversationService>();

        services.AddScoped<CopilotTool, FindRequisitionsTool>();
        services.AddScoped<CopilotTool, GetRequisitionTool>();
        services.AddScoped<CopilotTool, FindPurchaseOrdersTool>();
        services.AddScoped<CopilotTool, GetPurchaseOrderTool>();
        services.AddScoped<CopilotTool, FindRfqsTool>();
        services.AddScoped<CopilotTool, GetBudgetsTool>();
        services.AddScoped<CopilotTool, FindInvoicesTool>();
        services.AddScoped<CopilotTool, FindSuppliersTool>();
        services.AddScoped<CopilotTool, FindStockTool>();
        services.AddScoped<CopilotTool, MyApprovalsTool>();
        services.AddScoped<CopilotTool, SpendSummaryTool>();
        return services;
    }

    public static IEndpointRouteBuilder MapCopilotEndpoints(this IEndpointRouteBuilder app)
    {
        CopilotEndpoints.Map(app);
        return app;
    }
}
