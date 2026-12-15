using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using VivaBev.Reporting.Application;
using VivaBev.SharedKernel.Security;
using VivaBev.SharedKernel.Time;

namespace VivaBev.Reporting.Endpoints;

internal static class ReportEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports").WithTags("Reports").RequireAuthorization(Permissions.Reports.View);

        // Procurement and spend for a fiscal year; the current one if none is given
        group.MapGet("/spend", async (int? fiscalYear, SpendReportService service, TimeProvider clock, CancellationToken ct) =>
        {
            var current = FiscalCalendar.FiscalYearOf(clock.GetUtcNow().UtcDateTime);
            var year = fiscalYear ?? current;
            if (year < current - 5 || year > current)
                return Results.Problem($"Choose a fiscal year between FY{current - 5} and FY{current}.", statusCode: 400);
            return Results.Ok(await service.BuildAsync(year, ct));
        });
    }
}
