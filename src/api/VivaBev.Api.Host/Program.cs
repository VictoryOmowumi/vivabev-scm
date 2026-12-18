using VivaBev.Api.Host;
using VivaBev.Approvals;
using VivaBev.Audit;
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
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Cross-cutting services
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddVivaBevPersistence();
builder.Services.AddDocumentNumbering(builder.Configuration);
builder.Services.AddAuditTrail(builder.Configuration);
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

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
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

app.Run();
