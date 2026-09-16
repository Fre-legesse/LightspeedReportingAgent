using LightspeedMcp.Server.Models;

namespace LightspeedMcp.Server.Services;

public interface IDailyKpiService
{
    Task<DailyKpiSummary> GetDailyKpisAsync(DateOnly reportingDate, CancellationToken cancellationToken);
}
