using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Data;
using LightspeedMcp.Server.Models;
using Microsoft.Extensions.Options;

namespace LightspeedMcp.Server.Services;

public sealed class DataverseMetadataService(
    IDataverseClient client, IOptions<DataverseOptions> options) : IDataverseMetadataService
{
    public async Task<DailyKpiSchema> GetDailyKpiSchemaAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await ReadDailyKpiSchemaAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new DataverseException("SchemaMismatch", "Dataverse returned incomplete or unexpected reporting metadata.");
        }
    }

    private async Task<DailyKpiSchema> ReadDailyKpiSchemaAsync(CancellationToken cancellationToken)
    {
        var entitySets = new Dictionary<string, string>();
        foreach (var (table, columns) in DailyKpiColumns.Required)
        {
            var logicalName = options.Value.Tables[table];
            var metadata = await client.GetTableMetadataAsync(logicalName, cancellationToken);
            if (metadata.Error is { } error) throw new DataverseException(error.Code, error.Message, error.StatusCode);
            entitySets.Add(table, metadata.EntitySetName!);
            var attributes = await client.GetMetadataAsync(logicalName, null, null, cancellationToken);
            var names = attributes.EnumerateArray().Select(a => a.GetProperty("LogicalName").GetString()).ToHashSet(StringComparer.Ordinal);
            if (columns.Split(',').Any(column => !names.Contains(column)))
                throw new DataverseException("SchemaMismatch", "A required reporting column is missing from Dataverse metadata.");
        }

        var date = await client.GetMetadataAsync(options.Value.Tables["Sale"], "cr9b1_saledateandtime", "DateTime", cancellationToken);
        if (!date.TryGetProperty("DateTimeBehavior", out var behavior)
            || !behavior.TryGetProperty("Value", out var value) || value.GetString() != "UserLocal")
            throw new DataverseException("SchemaMismatch", "The reporting date column must use the verified UserLocal behavior.");

        var category = await client.GetMetadataAsync(options.Value.Tables["Product"], "cr9b1_salescategory", "Picklist", cancellationToken);
        var choices = category.GetProperty("OptionSet").GetProperty("Options").EnumerateArray()
            .Where(option => option.GetProperty("Label").GetProperty("LocalizedLabels").EnumerateArray()
                .Any(label => label.GetProperty("Label").GetString() == "MVP"))
            .Select(option => option.GetProperty("Value").GetInt32()).Distinct().ToArray();
        if (choices.Length != 1) throw new DataverseException("SchemaMismatch", "The MVP category could not be uniquely resolved from metadata.");
        return new DailyKpiSchema(entitySets, choices[0]);
    }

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
