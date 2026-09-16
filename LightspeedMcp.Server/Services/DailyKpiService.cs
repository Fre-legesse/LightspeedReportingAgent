using System.Globalization;
using LightspeedMcp.Server.Data;
using LightspeedMcp.Server.Models;

namespace LightspeedMcp.Server.Services;

public sealed class DailyKpiService(IDailyKpiRepository repository, ILogger<DailyKpiService> logger) : IDailyKpiService
{
    public async Task<DailyKpiSummary> GetDailyKpisAsync(DateOnly reportingDate, CancellationToken cancellationToken)
    {
        var data = await repository.GetDailyDataAsync(reportingDate, cancellationToken);
        var (start, end) = ReportingDate.UtcBounds(reportingDate);
        var sales = data.Sales.Where(s => s.IsCompleted == true && s.IsVoided == false
            && s.SaleDate >= start && s.SaleDate < end).ToArray();
        var transactions = new Dictionary<long, long?>();
        var stores = new Dictionary<long, Totals>();
        var unknownStore = new Totals();
        Totals Store(long? id) => id is { } key
            ? stores.TryGetValue(key, out var existing) ? existing : stores[key] = new Totals()
            : unknownStore;
        // Include the complete Shop catalog, including shops with no qualifying sales.
        foreach (var shop in data.Shops)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (shop.ShopIdentifier is { } id) Store(id);
        }
        var revenue = 0m;
        foreach (var sale in sales)
        {
            cancellationToken.ThrowIfCancellationRequested();
            revenue += sale.TotalAmount ?? 0;
            Store(sale.ShopIdentifier).Revenue += sale.TotalAmount ?? 0;
            Store(sale.ShopIdentifier).HasSales = true;
            if (sale.SaleIdentifier is not { } id)
            {
                logger.LogWarning("A qualifying Sale has no valid identifier; its revenue is retained but it cannot be joined or counted as a transaction.");
                continue;
            }
            if (transactions.TryGetValue(id, out var shop) && shop != sale.ShopIdentifier)
                throw new DataverseException("AmbiguousIdentifier", "A sale identifier is associated with multiple stores; reporting cannot safely join its lines.");
            transactions[id] = sale.ShopIdentifier;
            Store(sale.ShopIdentifier).Transactions.Add(id);
        }

        var products = new Dictionary<long, bool>();
        foreach (var product in data.Products)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (product.ItemIdentifier is not { } id) { logger.LogWarning("A Product has no valid item identifier and was ignored for joining."); continue; }
            var isMvp = product.SalesCategory == data.MvpCategory;
            if (products.TryGetValue(id, out var existing) && existing != isMvp)
                throw new DataverseException("AmbiguousIdentifier", "An item identifier has conflicting product categories.");
            products[id] = isMvp;
        }

        decimal units = 0, mvp = 0;
        foreach (var line in data.Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryIdentifier(line.SaleIdentifier, out var saleId))
            {
                logger.LogWarning("A SaleLine has a malformed sale identifier and was ignored.");
                continue;
            }
            if (!transactions.TryGetValue(saleId, out var shopId)) continue;
            var quantity = line.QuantitySold ?? 0;
            units += quantity;
            Store(shopId).Units += quantity;
            if (!TryIdentifier(line.ItemIdentifier, out var itemId))
            {
                logger.LogWarning("A qualifying SaleLine has a malformed item identifier; its units are retained but its product join was ignored.");
                continue;
            }
            if (!products.TryGetValue(itemId, out var isMvp))
            {
                logger.LogWarning("A qualifying SaleLine has no matching Product; its MVP contribution is unknown and was excluded.");
                continue;
            }
            if (!isMvp) continue;
            var amount = line.TotalCalculatedAmount ?? 0;
            mvp += amount;
            Store(shopId).Mvp += amount;
        }

        var shopNames = data.Shops.Where(s => s.ShopIdentifier.HasValue).GroupBy(s => s.ShopIdentifier!.Value)
            .ToDictionary(g => g.Key, g => g.First().Name);
        var results = stores.OrderBy(s => s.Key).Select(s => ToStore(s.Key, shopNames.GetValueOrDefault(s.Key), s.Value)).ToList();
        if (unknownStore.HasSales) results.Add(ToStore(null, null, unknownStore));
        return new DailyKpiSummary
        {
            ReportingDate = reportingDate,
            Revenue = revenue,
            TransactionCount = transactions.Count,
            UnitsSold = units,
            MvpSales = mvp,
            StoreResults = results
        };
    }

    public static bool TryIdentifier(string? text, out long identifier) =>
        long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out identifier);

    private static StoreDailyKpi ToStore(long? id, string? name, Totals totals) => new()
    {
        ShopId = id,
        ShopName = name,
        Revenue = totals.Revenue,
        TransactionCount = totals.Transactions.Count,
        UnitsSold = totals.Units,
        MvpSales = totals.Mvp
    };

    private sealed class Totals
    {
        public decimal Revenue, Units, Mvp;
        public bool HasSales;
        public HashSet<long> Transactions { get; } = [];
    }
}
