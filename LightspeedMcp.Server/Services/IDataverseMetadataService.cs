using LightspeedMcp.Server.Models;

namespace LightspeedMcp.Server.Services;

public interface IDataverseMetadataService
{
    Task<DataverseDiagnosticResult> DiagnoseAsync(CancellationToken cancellationToken);
}
