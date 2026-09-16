namespace LightspeedMcp.Server.Models;

public sealed record StoreDailyKpi : KpiMetrics
{
    public long? ShopId { get; init; }
    public string? ShopName { get; init; }
}
