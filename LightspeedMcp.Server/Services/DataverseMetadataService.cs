using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Data;
using LightspeedMcp.Server.Models;
using Microsoft.Extensions.Options;

namespace LightspeedMcp.Server.Services;

public sealed class DataverseMetadataService(
    IDataverseClient client, IOptions<DataverseOptions> options) : IDataverseMetadataService
{
    public async Task<DataverseDiagnosticResult> DiagnoseAsync(CancellationToken cancellationToken)
    {
        var tables = new List<DataverseTableMetadata>();
        foreach (var logicalName in options.Value.Tables.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            tables.Add(await client.GetTableMetadataAsync(logicalName, cancellationToken));
        }

        return new DataverseDiagnosticResult(
            tables.All(table => table.Error is null),
            options.Value.EnvironmentUrl,
            options.Value.ApiVersion,
            tables);
    }
}
