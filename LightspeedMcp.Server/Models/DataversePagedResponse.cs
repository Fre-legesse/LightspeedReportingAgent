using System.Text.Json.Serialization;

namespace LightspeedMcp.Server.Models;

public sealed class DataversePagedResponse<T>
{
    [JsonPropertyName("value")]
    public List<T>? Value { get; set; }
    [JsonPropertyName("@odata.nextLink")]
    public string? NextLink { get; set; }
}
