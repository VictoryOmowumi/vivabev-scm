using VivaBev.Api.Host;
using VivaBev.Approvals;
using VivaBev.Audit;
using VivaBev.Notifications;
using VivaBev.Catalogue;
using VivaBev.Copilot;
using VivaBev.Finance;
using VivaBev.Identity;
using VivaBev.Infrastructure.Persistence;
using VivaBev.Inventory;
using VivaBev.Numbering;
using VivaBev.Procurement;
using VivaBev.Reporting;
using VivaBev.SharedKernel.Abstractions;
using VivaBev.Suppliers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Cross-cutting services
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddHealthChecks();

// Behind a reverse proxy (Caddy on the server), the client's address and the original https come in headers.
// Only trusted when a deployment says so: the proxy is then the only way in.
var behindProxy = builder.Configuration.GetValue<bool>("Hosting:BehindProxy");
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear(); // the proxy is another container on a private network
        options.KnownProxies.Clear();
    });
}

// Sign-in cookies are encrypted with keys that must survive restarts and redeploys, or everyone is signed out
if (builder.Configuration["Hosting:DataProtectionKeysPath"] is { Length: > 0 } keysPath)
{
    builder.Services.AddDataProtection()
        .SetApplicationName("VivaBev.Scm")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
builder.Services.AddVivaBevPersistence();
builder.Services.AddDocumentNumbering(builder.Configuration);
builder.Services.AddAuditTrail(builder.Configuration);
builder.Services.AddNotifications(builder.Configuration);
builder.Services.AddApprovals(builder.Configuration);

// Modules
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddCatalogueModule(builder.Configuration);
builder.Services.AddSuppliersModule(builder.Configuration);
builder.Services.AddProcurementModule(builder.Configuration);
builder.Services.AddFinanceModule(builder.Configuration);
builder.Services.AddInventoryModule(builder.Configuration);
builder.Services.AddReportingModule();
builder.Services.AddCopilotModule(builder.Configuration);

var app = builder.Build();

if (behindProxy)
    app.UseForwardedHeaders();
app.UseExceptionHandler();

// A deployment can bring its own database up to date on startup (single instance only)
if (app.Configuration.GetValue<bool>("Hosting:MigrateOnStartup"))
    await app.Services.MigrateModuleDatabasesAsync();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Demo users, budgets, catalogue, suppliers and approval policies: always in development, and on a public demo
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Demo:Seed"))
{
    await app.Services.SeedIdentityAsync();
    await app.Services.SeedFinanceAsync();
    await app.Services.SeedApprovalsAsync();
    await app.Services.SeedCatalogueAsync();
    await app.Services.SeedSuppliersAsync();
}

app.UseHttpsRedirection();
app.UseAuthentication();   // who is this? reads the cookie
app.UseAuthorization();    // are they allowed? checks the endpoint's policy

app.MapAuthEndpoints();
app.MapOrganisationEndpoints();
app.MapCatalogueEndpoints();
app.MapSuppliersEndpoints();
app.MapProcurementEndpoints();
app.MapApprovalsEndpoints();
app.MapFinanceEndpoints();
app.MapInventoryEndpoints();
app.MapReportingEndpoints();
app.MapCopilotEndpoints();
app.MapNotificationEndpoints();
app.MapHealthChecks("/health");

// In a deployment the API also serves the React app (built into wwwroot), so the site and its API share one
// address and the sign-in cookie just works. In development, Vite serves it instead.
if (Directory.Exists(Path.Combine(app.Environment.ContentRootPath, "wwwroot")))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapFallback("/api/{**rest}", () => Results.NotFound()); // a wrong API path is a 404, not the app
    app.MapFallbackToFile("index.html");
}

app.Run();
