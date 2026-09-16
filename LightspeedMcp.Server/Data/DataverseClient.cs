using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Azure.Core;
using Azure.Identity;
using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Models;
using Microsoft.Extensions.Options;

namespace LightspeedMcp.Server.Data;

public sealed class DataverseClient(HttpClient httpClient, TokenCredential credential,
    IOptions<DataverseOptions> options) : IDataverseClient
{
    public async Task<DataverseTableMetadata> GetTableMetadataAsync(string logicalName, CancellationToken cancellationToken)
    {
        EnsureTable(logicalName);
        try
        {
            var root = await GetJsonAsync($"EntityDefinitions(LogicalName='{logicalName}')?$select=LogicalName,EntitySetName,PrimaryIdAttribute", cancellationToken);
            if (ReadString(root, "LogicalName") != logicalName
                || ReadString(root, "EntitySetName") is not { Length: > 0 } entitySet
                || ReadString(root, "PrimaryIdAttribute") is not { Length: > 0 } primaryId)
                throw new DataverseException("InvalidMetadata", "Dataverse returned incomplete or unexpected metadata.");
            EnsureName(entitySet);
            return new(logicalName, entitySet, primaryId);
        }
        catch (DataverseException ex)
        {
            return new(logicalName, null, null, new(ex.Code, ex.Message, ex.StatusCode));
        }
    }

    public async Task<JsonElement> GetMetadataAsync(string logicalName, string? attribute, string? metadataType, CancellationToken cancellationToken)
    {
        EnsureTable(logicalName);
        var path = $"EntityDefinitions(LogicalName='{logicalName}')/Attributes";
        if (attribute is null)
        {
            var attributes = await GetPagesAsync<JsonElement>(path + "?$select=LogicalName,AttributeType", cancellationToken);
            return JsonSerializer.SerializeToElement(attributes);
        }
        EnsureName(attribute);
        path += $"(LogicalName='{attribute}')/Microsoft.Dynamics.CRM.";
        path += metadataType switch
        {
            "DateTime" => "DateTimeAttributeMetadata?$select=LogicalName,DateTimeBehavior",
            "Picklist" => "PicklistAttributeMetadata?$select=LogicalName&$expand=OptionSet",
            _ => throw new ArgumentException("Unsupported metadata type.", nameof(metadataType))
        };
        return await GetJsonAsync(path, cancellationToken);
    }

    public Task<IReadOnlyList<T>> GetRecordsAsync<T>(string entitySetName, string select, string? filter, CancellationToken cancellationToken)
    {
        EnsureName(entitySetName);
        var path = entitySetName + "?$select=" + Uri.EscapeDataString(select);
        if (filter is not null) path += "&$filter=" + Uri.EscapeDataString(filter);
        return GetPagesAsync<T>(path, cancellationToken);
    }

    private async Task<IReadOnlyList<T>> GetPagesAsync<T>(string path, CancellationToken cancellationToken)
    {
        var records = new List<T>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        string? next = path;
        while (next is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!visited.Add(next)) throw new DataverseException("InvalidPaging", "Dataverse repeated a paging link.");
            var json = await GetJsonAsync(next, cancellationToken);
            DataversePagedResponse<T>? page;
            try { page = json.Deserialize<DataversePagedResponse<T>>(); }
            catch (JsonException) { throw new DataverseException("InvalidResponse", "Dataverse returned invalid record data."); }
            if (page?.Value is null) throw new DataverseException("InvalidResponse", "Dataverse returned an invalid page.");
            records.AddRange(page.Value);
            next = page.NextLink;
            if (next is not null) DataverseLinkValidator.Validate(next);
        }
        return records;
    }

    private async Task<JsonElement> GetJsonAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var uri = new Uri(httpClient.BaseAddress!, path);
            DataverseLinkValidator.Validate(uri.AbsoluteUri);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("OData-Version", "4.0");
            request.Headers.Add("OData-MaxVersion", "4.0");
            request.Headers.TryAddWithoutValidation("If-None-Match", "null");
            request.Headers.Add("Prefer", "odata.maxpagesize=5000");
            var token = await credential.GetTokenAsync(new TokenRequestContext(
                [$"{options.Value.EnvironmentUrl.TrimEnd('/')}/.default"]), cancellationToken);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var code = "DataverseRequestFailed";
                try
                {
                    using var error = JsonDocument.Parse(body);
                    if (error.RootElement.ValueKind == JsonValueKind.Object
                        && error.RootElement.TryGetProperty("error", out var detail)
                        && ReadString(detail, "code") is { } value
                        && Regex.IsMatch(value, @"\A0x[0-9a-fA-F]{8}\z")) code = value;
                }
                catch (JsonException) { }
                throw new DataverseException(code, "Dataverse rejected the read-only request.", (int)response.StatusCode);
            }
            using var document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }
        catch (AuthenticationFailedException)
        {
            throw new DataverseException("AuthenticationFailed", "Azure CLI authentication failed. Sign in with az login using an account with access to this environment.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DataverseException("RequestTimeout", "The Dataverse request timed out.");
        }
        catch (HttpRequestException)
        {
            throw new DataverseException("ConnectionFailed", "The Dataverse request could not be completed.");
        }
        catch (JsonException)
        {
            throw new DataverseException("InvalidMetadata", "Dataverse returned invalid JSON data.");
        }
    }

    private void EnsureTable(string logicalName)
    {
        if (!options.Value.Tables.Values.Contains(logicalName, StringComparer.Ordinal))
            throw new ArgumentException("Only configured table logical names are allowed.", nameof(logicalName));
        EnsureName(logicalName);
    }

    private static void EnsureName(string name)
    {
        if (!Regex.IsMatch(name, @"\A[a-zA-Z][a-zA-Z0-9_]*\z"))
            throw new DataverseException("InvalidMetadata", "Dataverse metadata contains an invalid name.");
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
