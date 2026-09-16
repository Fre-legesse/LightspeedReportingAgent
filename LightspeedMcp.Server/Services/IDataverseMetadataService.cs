using LightspeedMcp.Server.Models;

namespace LightspeedMcp.Server.Services;

public interface IDataverseMetadataService
{
    Task<DailyKpiSchema> GetDailyKpiSchemaAsync(CancellationToken cancellationToken);
    Task<DataverseDiagnosticResult> DiagnoseAsync(CancellationToken cancellationToken);
}
