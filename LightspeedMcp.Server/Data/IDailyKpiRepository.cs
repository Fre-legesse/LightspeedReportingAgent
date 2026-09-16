using LightspeedMcp.Server.Models;

namespace LightspeedMcp.Server.Data;

public interface IDailyKpiRepository
{
    Task<DailyKpiData> GetDailyDataAsync(DateOnly reportingDate, CancellationToken cancellationToken);
}
