using LightspeedMcp.Server.Data;
using LightspeedMcp.Server.Models;
using LightspeedMcp.Server.Services;
using Microsoft.Extensions.Logging;

namespace LightspeedMcp.Server.Tests;

public sealed class DailyKpiTests
{
    private static readonly DateOnly Day = new(2026, 3, 8);
    private static Sale Sale(long id = 1, long shop = 1, decimal amount = 100) => new()
    {
        SaleIdentifier = id,
        ShopIdentifier = shop,
        TotalAmount = amount,
        SaleDate = new DateTimeOffset(2026, 3, 8, 12, 0, 0, TimeSpan.Zero),
        IsCompleted = true,
        IsVoided = false
    };
    private static SaleLine Line(string sale = "1", string item = "10", decimal quantity = 2, decimal amount = 25) => new()
    {
        SaleIdentifier = sale,
        ItemIdentifier = item,
        QuantitySold = quantity,
        TotalCalculatedAmount = amount
    };
    private static Task<DailyKpiSummary> Calculate(Sale[] sales, SaleLine[]? lines = null, Product[]? products = null, TestLogger? logger = null) =>
        new DailyKpiService(new Repository(new(sales, lines ?? [Line()], products ?? [new Product { ItemIdentifier = 10, SalesCategory = 0 }],
            [new Shop { ShopIdentifier = 1, Name = "First" }, new Shop { ShopIdentifier = 2, Name = "Second" }], 0)), logger ?? new())
            .GetDailyKpisAsync(Day, CancellationToken.None);

    [Fact] public async Task Upt() => Assert.Equal(2m, (await Calculate([Sale()])).Upt);
    [Fact] public async Task Atv() => Assert.Equal(100m, (await Calculate([Sale()])).Atv);
    [Fact] public async Task MvpPercentageIsRatio() => Assert.Equal(0.25m, (await Calculate([Sale()])).MvpPercentage);
    [Fact] public async Task RevenueComesOnlyFromSales() => Assert.Equal(100m, (await Calculate([Sale()])).Revenue);
    [Fact]
    public async Task ZeroTransactions()
    {
        var result = await Calculate([]);
        Assert.Equal(0, result.TransactionCount); Assert.Equal(0, result.Upt); Assert.Equal(0, result.Atv);
    }
    [Fact] public async Task ZeroRevenue() => Assert.Equal(0, (await Calculate([Sale(amount: 0)])).MvpPercentage);
    [Fact] public async Task CompletedSaleIncluded() => Assert.Equal(1, (await Calculate([Sale()])).TransactionCount);
    [Fact] public async Task IncompleteSaleExcluded() => Assert.Equal(0, (await Calculate([Sale() with { IsCompleted = false }])).Revenue);
    [Fact] public async Task VoidedSaleExcluded() => Assert.Equal(0, (await Calculate([Sale() with { IsVoided = true }])).UnitsSold);
    [Fact]
    public async Task EasternDateUsesInclusiveStartExclusiveEnd()
    {
        var (start, end) = ReportingDate.UtcBounds(Day);
        var result = await Calculate([Sale(1) with { SaleDate = start }, Sale(2) with { SaleDate = end.AddTicks(-1) },
            Sale(3) with { SaleDate = start.AddTicks(-1) }, Sale(4) with { SaleDate = end }]);
        Assert.Equal(2, result.TransactionCount); Assert.Equal(200, result.Revenue);
        Assert.Equal(23, (end - start).TotalHours);
        var fall = ReportingDate.UtcBounds(new DateOnly(2026, 11, 1));
        Assert.Equal(25, (fall.End - fall.Start).TotalHours);
    }
    [Fact]
    public async Task TransactionsAreDistinctAndLinesNotMultiplied()
    {
        var result = await Calculate([Sale(), Sale(amount: 20)]);
        Assert.Equal(1, result.TransactionCount); Assert.Equal(120, result.Revenue); Assert.Equal(2, result.UnitsSold);
    }
    [Fact]
    public async Task SaleToLineJoinNormalizesText()
    {
        var result = await Calculate([Sale()], [Line(" 0001 "), Line("2", quantity: 100)]);
        Assert.Equal(2, result.UnitsSold);
    }
    [Fact]
    public async Task ProductJoinNormalizesTextAndUsesCategory()
    {
        var result = await Calculate([Sale()], [Line(item: " 0010 "), Line(item: "11", amount: 1000)],
            [new Product { ItemIdentifier = 10, SalesCategory = 0 }, new Product { ItemIdentifier = 11, SalesCategory = 1 }]);
        Assert.Equal(25, result.MvpSales); Assert.Equal(4, result.UnitsSold);
    }
    [Theory]
    [InlineData("bad")]
    [InlineData("1.5")]
    [InlineData("1e0")]
    [InlineData("9223372036854775808")]
    [InlineData("")]
    [InlineData(null)]
    public async Task MalformedSaleIdentifiersWarnAndAreIgnored(string? identifier)
    {
        var logger = new TestLogger();
        var result = await Calculate([Sale()], [Line() with { SaleIdentifier = identifier }], logger: logger);
        Assert.Equal(0, result.UnitsSold); Assert.True(logger.Warnings > 0);
    }
    [Fact]
    public async Task MalformedItemIdentifierDoesNotDiscardUnits()
    {
        var logger = new TestLogger();
        var result = await Calculate([Sale()], [Line(item: "bad")], logger: logger);
        Assert.Equal(2, result.UnitsSold); Assert.Equal(0, result.MvpSales); Assert.True(logger.Warnings > 0);
    }
    [Fact]
    public async Task GroupsStores()
    {
        var result = await Calculate([Sale(), Sale(2, 2, 200)], [Line(), Line("2", quantity: 3, amount: 50)]);
        Assert.Equal(2, result.StoreResults.Count);
        Assert.Equal("First", result.StoreResults[0].ShopName);
        Assert.Equal(200, result.StoreResults[1].Revenue);
        Assert.Equal(3, result.StoreResults[1].Upt);
        Assert.Equal(0.25m, result.StoreResults[1].MvpPercentage);
        Assert.Equal(result.Revenue, result.StoreResults.Sum(s => s.Revenue));
        Assert.Equal(result.UnitsSold, result.StoreResults.Sum(s => s.UnitsSold));
    }
    [Fact]
    public async Task TrafficAndConversionAreNull()
    {
        var result = await Calculate([Sale()]);
        Assert.Null(result.Traffic); Assert.Null(result.ConversionRate);
        Assert.All(result.StoreResults, store => { Assert.Null(store.Traffic); Assert.Null(store.ConversionRate); });
    }
    [Fact]
    public async Task FullTenShopCatalogIsReturnedWithoutSales()
    {
        var shops = Enumerable.Range(1, 10).Select(id => new Shop { ShopIdentifier = id, Name = $"Shop {id}" }).ToArray();
        var result = await new DailyKpiService(new Repository(new([], [], [], shops, 0)), new TestLogger())
            .GetDailyKpisAsync(Day, CancellationToken.None);
        Assert.Equal(10, result.StoreResults.Count);
        Assert.All(result.StoreResults, store =>
        {
            Assert.Equal(0, store.Revenue);
            Assert.Equal(0, store.TransactionCount);
            Assert.Equal(0, store.Upt);
            Assert.Equal(0, store.Atv);
            Assert.Equal(0, store.MvpPercentage);
            Assert.Null(store.Traffic);
            Assert.Null(store.ConversionRate);
        });
    }

    [Fact]
    public async Task StoreWithoutSalesIsIncludedAlongsideActiveStore()
    {
        var result = await Calculate([Sale()]);
        Assert.Equal(2, result.StoreResults.Count);
        Assert.Equal(100, result.Revenue);
        Assert.Equal(100, result.StoreResults[0].Revenue);
        Assert.Equal(0, result.StoreResults[1].Revenue);
        Assert.Equal("Second", result.StoreResults[1].ShopName);
    }
    [Fact]
    public async Task AmbiguousSaleStoreJoinFailsSafely() =>
        await Assert.ThrowsAsync<DataverseException>(() => Calculate([Sale(), Sale(shop: 2)]));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("03/08/2026")]
    [InlineData("2026-3-08")]
    [InlineData("2019-12-31")]
    [InlineData("2026-02-30")]
    [InlineData("2026-03-09")]
    public void InvalidDates(string? value) => Assert.False(ReportingDate.TryParse(value,
        new DateTimeOffset(2026, 3, 9, 1, 0, 0, TimeSpan.Zero), out _));
    [Fact]
    public void CurrentEasternDateAllowed() => Assert.True(ReportingDate.TryParse("2026-03-08",
        new DateTimeOffset(2026, 3, 9, 1, 0, 0, TimeSpan.Zero), out _));

    private sealed class Repository(DailyKpiData data) : IDailyKpiRepository
    {
        public Task<DailyKpiData> GetDailyDataAsync(DateOnly reportingDate, CancellationToken cancellationToken) => Task.FromResult(data);
    }
    private sealed class TestLogger : ILogger<DailyKpiService>
    {
        public int Warnings { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (logLevel == LogLevel.Warning) Warnings++; }
    }
}
