using System.Text.Json.Serialization;

namespace LightspeedMcp.Server.Models;

public sealed record Sale
{
    [JsonPropertyName("cr9b1_saleid")] public Guid Id { get; init; }
    [JsonPropertyName("cr9b1_saleidentifier")] public long? SaleIdentifier { get; init; }
    [JsonPropertyName("cr9b1_shopidentifier")] public long? ShopIdentifier { get; init; }
    [JsonPropertyName("cr9b1_employeeidentifier")] public long? EmployeeIdentifier { get; init; }
    [JsonPropertyName("cr9b1_saledateandtime")] public DateTimeOffset? SaleDate { get; init; }
    [JsonPropertyName("cr9b1_completiontime")] public DateTimeOffset? CompletionTime { get; init; }
    [JsonPropertyName("cr9b1_totalamount")] public decimal? TotalAmount { get; init; }
    [JsonPropertyName("cr9b1_iscompleted")] public bool? IsCompleted { get; init; }
    [JsonPropertyName("cr9b1_isvoided")] public bool? IsVoided { get; init; }
}

public sealed record SaleLine
{
    [JsonPropertyName("cr9b1_salelineid")] public Guid Id { get; init; }
    [JsonPropertyName("cr9b1_saleidentifier")] public string? SaleIdentifier { get; init; }
    [JsonPropertyName("cr9b1_itemidentifier")] public string? ItemIdentifier { get; init; }
    [JsonPropertyName("cr9b1_quantitysold")] public decimal? QuantitySold { get; init; }
    [JsonPropertyName("cr9b1_totalcalculatedamount")] public decimal? TotalCalculatedAmount { get; init; }
}

public sealed record Product
{
    [JsonPropertyName("cr9b1_productid")] public Guid Id { get; init; }
    [JsonPropertyName("cr9b1_productid1")] public long? ItemIdentifier { get; init; }
    [JsonPropertyName("cr9b1_productdescription")] public string? Description { get; init; }
    [JsonPropertyName("cr9b1_skucode")] public string? Sku { get; init; }
    [JsonPropertyName("cr9b1_salescategory")] public int? SalesCategory { get; init; }
}

public sealed record Shop
{
    [JsonPropertyName("cr9b1_shopid")] public Guid Id { get; init; }
    [JsonPropertyName("cr9b1_shopidentifier")] public long? ShopIdentifier { get; init; }
    [JsonPropertyName("cr9b1_shopname")] public string? Name { get; init; }
}

public sealed record DailyKpiData(IReadOnlyList<Sale> Sales, IReadOnlyList<SaleLine> Lines,
    IReadOnlyList<Product> Products, IReadOnlyList<Shop> Shops, int MvpCategory);
