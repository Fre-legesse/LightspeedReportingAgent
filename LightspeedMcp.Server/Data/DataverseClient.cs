using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Azure.Core;
using Azure.Identity;
using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Models;
using Microsoft.Extensions.Options;

namespace LightspeedMcp.Server.Data;

public sealed class DataverseClient(
    HttpClient httpClient,
    TokenCredential credential,
    IOptions<DataverseOptions> options) : IDataverseClient
{
    public async Task<DataverseTableMetadata> GetTableMetadataAsync(
        string logicalName, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Tables.Values.Contains(logicalName, StringComparer.Ordinal))
            throw new ArgumentException("Only configured table logical names are allowed.", nameof(logicalName));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"EntityDefinitions(LogicalName='{logicalName}')?$select=LogicalName,EntitySetName,PrimaryIdAttribute");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("OData-Version", "4.0");
            request.Headers.Add("OData-MaxVersion", "4.0");
            request.Headers.TryAddWithoutValidation("If-None-Match", "null");

            var token = await credential.GetTokenAsync(
                new TokenRequestContext([$"{settings.EnvironmentUrl.TrimEnd('/')}/.default"]), cancellationToken);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            using var response = await httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                // Only a validated Dataverse error code is retained; messages and raw bodies
                // can contain sensitive information and are never returned or logged.
                var code = "DataverseRequestFailed";
                try
                {
                    using var errorBody = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                    if (errorBody.RootElement.ValueKind == JsonValueKind.Object
                        && errorBody.RootElement.TryGetProperty("error", out var error)
                        && error.ValueKind == JsonValueKind.Object
                        && error.TryGetProperty("code", out var errorCode)
                        && errorCode.ValueKind == JsonValueKind.String
                        && errorCode.GetString() is { } value
                        && Regex.IsMatch(value, @"\A0x[0-9a-fA-F]{8}\z"))
                        code = value;
                }
                catch (JsonException) { }

                return Failure(logicalName, code, "Dataverse rejected the metadata request.", (int)response.StatusCode);
            }

            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = body.RootElement;
            if (ReadString(root, "LogicalName") != logicalName
                || ReadString(root, "EntitySetName") is not { Length: > 0 } entitySetName
                || ReadString(root, "PrimaryIdAttribute") is not { Length: > 0 } primaryIdAttribute)
                return Failure(logicalName, "InvalidMetadata", "Dataverse returned incomplete or unexpected metadata.");

            return new DataverseTableMetadata(logicalName, entitySetName, primaryIdAttribute);
        }
        catch (AuthenticationFailedException)
        {
            return Failure(logicalName, "AuthenticationFailed", "Azure CLI authentication failed. Sign in with az login using an account with access to this environment.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure(logicalName, "RequestTimeout", "The Dataverse request timed out.");
        }
        catch (HttpRequestException)
        {
            return Failure(logicalName, "ConnectionFailed", "The Dataverse request could not be completed.");
        }
        catch (JsonException)
        {
            return Failure(logicalName, "InvalidMetadata", "Dataverse returned invalid JSON metadata.");
        }
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DataverseTableMetadata Failure(string name, string code, string message, int? statusCode = null) =>
        new(name, null, null, new DataverseDiagnosticError(code, message, statusCode));
}
