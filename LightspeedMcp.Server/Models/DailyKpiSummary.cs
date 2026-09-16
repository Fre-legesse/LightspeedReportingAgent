namespace LightspeedMcp.Server.Models;

public record KpiMetrics
{
    public decimal Revenue { get; init; }
    public int TransactionCount { get; init; }
    public decimal UnitsSold { get; init; }
    public decimal Upt => TransactionCount == 0 ? 0 : UnitsSold / TransactionCount;
    public decimal Atv => TransactionCount == 0 ? 0 : Revenue / TransactionCount;
    public decimal MvpSales { get; init; }
    public decimal MvpPercentage => Revenue == 0 ? 0 : MvpSales / Revenue;
    public int? Traffic => null;
    public decimal? ConversionRate => null;
}

public sealed record DailyKpiSummary : KpiMetrics
{
    public DateOnly ReportingDate { get; init; }
    public IReadOnlyList<StoreDailyKpi> StoreResults { get; init; } = [];
}
