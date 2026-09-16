using LightspeedMcp.Server.Models;

namespace LightspeedMcp.Server.Data;

public interface IDataverseClient
{
    Task<System.Text.Json.JsonElement> GetMetadataAsync(string logicalName, string? attribute, string? metadataType, CancellationToken cancellationToken);
    Task<IReadOnlyList<T>> GetRecordsAsync<T>(string entitySetName, string select, string? filter, CancellationToken cancellationToken);
    Task<DataverseTableMetadata> GetTableMetadataAsync(string logicalName, CancellationToken cancellationToken);
}
