namespace LightspeedMcp.Server.Models;

public sealed record StoreDailyPerformance
{
    public bool Found { get; init; }
    public required string Message { get; init; }
    public DateOnly ReportingDate { get; init; }
    public long ShopId { get; init; }
    public string? ShopName { get; init; }
    public decimal? Revenue { get; init; }
    public int? TransactionCount { get; init; }
    public decimal? UnitsSold { get; init; }
    public decimal? Upt { get; init; }
    public decimal? Atv { get; init; }
    public decimal? MvpSales { get; init; }
    public decimal? MvpPercentage { get; init; }
    public int? Traffic { get; init; }
    public decimal? ConversionRate { get; init; }
}
