namespace LightspeedMcp.Server.Models;

public sealed record DailyKpiSchema(IReadOnlyDictionary<string, string> EntitySets, int MvpCategory);

public static class DailyKpiColumns
{
    public const string Sale = "cr9b1_saleid,cr9b1_saleidentifier,cr9b1_shopidentifier,cr9b1_employeeidentifier,cr9b1_saledateandtime,cr9b1_completiontime,cr9b1_totalamount,cr9b1_iscompleted,cr9b1_isvoided";
    public const string SaleLine = "cr9b1_salelineid,cr9b1_saleidentifier,cr9b1_itemidentifier,cr9b1_quantitysold,cr9b1_totalcalculatedamount";
    public const string Product = "cr9b1_productid,cr9b1_productid1,cr9b1_productdescription,cr9b1_skucode,cr9b1_salescategory";
    public const string Shop = "cr9b1_shopid,cr9b1_shopidentifier,cr9b1_shopname";
    public static IReadOnlyDictionary<string, string> Required { get; } = new Dictionary<string, string>
    {
        ["Sale"] = Sale,
        ["SaleLine"] = SaleLine,
        ["Product"] = Product,
        ["Shop"] = Shop
    };
}
