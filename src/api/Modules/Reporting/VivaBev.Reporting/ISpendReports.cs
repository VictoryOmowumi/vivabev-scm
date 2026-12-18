namespace VivaBev.Reporting;

/// <summary>The spend report, for other parts of the system (Copilot). Callers check reports.view first.</summary>
public interface ISpendReports
{
    Task<SpendReportDto> BuildAsync(int fiscalYear, CancellationToken ct);
}
