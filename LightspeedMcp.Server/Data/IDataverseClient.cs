using LightspeedMcp.Server.Models;

namespace LightspeedMcp.Server.Data;

public interface IDataverseClient
{
    Task<DataverseTableMetadata> GetTableMetadataAsync(string logicalName, CancellationToken cancellationToken);
}
