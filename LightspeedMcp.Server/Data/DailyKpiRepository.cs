using System.Globalization;
using LightspeedMcp.Server.Models;
using LightspeedMcp.Server.Services;

namespace LightspeedMcp.Server.Data;

public sealed class DailyKpiRepository(IDataverseClient client, IDataverseMetadataService metadata) : IDailyKpiRepository
{
    public async Task<DailyKpiData> GetDailyDataAsync(DateOnly reportingDate, CancellationToken cancellationToken)
    {
        var schema = await metadata.GetDailyKpiSchemaAsync(cancellationToken);
        var (start, end) = ReportingDate.UtcBounds(reportingDate);
        var filter = $"cr9b1_iscompleted eq true and cr9b1_isvoided eq false and cr9b1_saledateandtime ge {start.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)} and cr9b1_saledateandtime lt {end.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)}";
        var sales = await client.GetRecordsAsync<Sale>(schema.EntitySets["Sale"], DailyKpiColumns.Sale, filter, cancellationToken);
        var shops = await client.GetRecordsAsync<Shop>(schema.EntitySets["Shop"], DailyKpiColumns.Shop, null, cancellationToken);
        if (sales.Count == 0) return new(sales, [], [], shops, schema.MvpCategory);

        // Text identifiers can contain whitespace or leading zeros. Exact OData text
        // comparisons would lose valid numeric joins, so normalize these joins locally.
        var lines = await client.GetRecordsAsync<SaleLine>(schema.EntitySets["SaleLine"], DailyKpiColumns.SaleLine, null, cancellationToken);
        var products = await client.GetRecordsAsync<Product>(schema.EntitySets["Product"], DailyKpiColumns.Product, null, cancellationToken);
        return new(sales, lines, products, shops, schema.MvpCategory);
    }
}
