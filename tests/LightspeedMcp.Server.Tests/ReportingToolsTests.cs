using System.ComponentModel;
using System.Reflection;
using LightspeedMcp.Server.Data;
using LightspeedMcp.Server.McpTools;
using LightspeedMcp.Server.Models;
using LightspeedMcp.Server.Services;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace LightspeedMcp.Server.Tests;

public sealed class ReportingToolsTests
{
    [Fact]
    public async Task DailyToolReturnsTheServiceSummaryUnchanged()
    {
        var service = new StubKpiService();
        using var cancellation = new CancellationTokenSource();
        var result = await new ReportingTools(service, new ReportingClock())
            .GetDailyKpisAsync("2026-03-08", cancellation.Token);
        Assert.Same(service.Summary, result);
        Assert.Equal(10, result.StoreResults.Count);
        Assert.Equal(new DateOnly(2026, 3, 8), Assert.Single(service.Calls).Date);
        Assert.Equal(cancellation.Token, service.Calls[0].Token);
        Assert.Null(result.Traffic);
        Assert.Null(result.ConversionRate);
    }

    [Theory]
    [InlineData("2020-01-01")]
    [InlineData("2024-02-29")]
    [InlineData("2026-03-08")]
    public async Task BothToolsAcceptValidDates(string date)
    {
        var service = new StubKpiService();
        var tools = new ReportingTools(service, new ReportingClock());
        await tools.GetDailyKpisAsync(date, CancellationToken.None);
        await tools.GetStoreDailyPerformanceAsync(date, 1, CancellationToken.None);
        Assert.Equal(2, service.Calls.Count);
        Assert.All(service.Calls, call => Assert.Equal(date, call.Date.ToString("yyyy-MM-dd")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("03/08/2026")]
    [InlineData("2026-3-08")]
    [InlineData("2026-03-08T00:00:00Z")]
    [InlineData("2026-02-30")]
    [InlineData("2019-12-31")]
    [InlineData("2026-03-09")]
    public async Task BothToolsRejectInvalidDatesWithoutCallingService(string? date)
    {
        var service = new StubKpiService();
        var tools = new ReportingTools(service, new ReportingClock());
        await Assert.ThrowsAsync<McpException>(() => tools.GetDailyKpisAsync(date!, CancellationToken.None));
        await Assert.ThrowsAsync<McpException>(() => tools.GetStoreDailyPerformanceAsync(date!, 1, CancellationToken.None));
        Assert.Empty(service.Calls);
    }

    [Fact]
    public async Task StoreToolCopiesEveryMetricFromTheRequestedStore()
    {
        var service = new StubKpiService();
        using var cancellation = new CancellationTokenSource();
        var result = await new ReportingTools(service, new ReportingClock())
            .GetStoreDailyPerformanceAsync("2026-03-08", 2, cancellation.Token);
        var store = service.Summary.StoreResults[1];
        Assert.True(result.Found);
        Assert.Equal(2, result.ShopId);
        Assert.Equal(store.ShopName, result.ShopName);
        Assert.Equal(new DateOnly(2026, 3, 8), result.ReportingDate);
        Assert.Equal(store.Revenue, result.Revenue);
        Assert.Equal(store.TransactionCount, result.TransactionCount);
        Assert.Equal(store.UnitsSold, result.UnitsSold);
        Assert.Equal(store.Upt, result.Upt);
        Assert.Equal(store.Atv, result.Atv);
        Assert.Equal(store.MvpSales, result.MvpSales);
        Assert.Equal(store.MvpPercentage, result.MvpPercentage);
        Assert.Null(result.Traffic);
        Assert.Null(result.ConversionRate);
        Assert.Equal(cancellation.Token, Assert.Single(service.Calls).Token);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    public async Task StoreToolRejectsNonpositiveIds(long shopId)
    {
        var service = new StubKpiService();
        await Assert.ThrowsAsync<McpException>(() => new ReportingTools(service, new ReportingClock())
            .GetStoreDailyPerformanceAsync("2026-03-08", shopId, CancellationToken.None));
        Assert.Empty(service.Calls);
    }

    [Fact]
    public async Task UnknownShopReturnsStructuredNotFound()
    {
        var service = new StubKpiService();
        var result = await new ReportingTools(service, new ReportingClock())
            .GetStoreDailyPerformanceAsync("2026-03-08", 999, CancellationToken.None);
        Assert.False(result.Found);
        Assert.Equal(999, result.ShopId);
        Assert.Equal("No shop with the requested ID was found.", result.Message);
        Assert.Null(result.ShopName);
        Assert.Null(result.Revenue);
        Assert.Null(result.Traffic);
        Assert.Null(result.ConversionRate);
        Assert.Single(service.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailuresNeverExposeUpstreamDetails(bool storeTool)
    {
        var service = new StubKpiService { Failure = new DataverseException("Internal", "private upstream URL and credentials") };
        var tools = new ReportingTools(service, new ReportingClock());
        var error = await Assert.ThrowsAsync<McpException>(async () =>
        {
            if (storeTool) await tools.GetStoreDailyPerformanceAsync("2026-03-08", 1, CancellationToken.None);
            else await tools.GetDailyKpisAsync("2026-03-08", CancellationToken.None);
        });
        Assert.Equal("Daily reporting is temporarily unavailable. Please try again later.", error.Message);
        Assert.Null(error.InnerException);
    }

    [Fact]
    public async Task CancellationPropagates()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var service = new StubKpiService();
        var tools = new ReportingTools(service, new ReportingClock());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tools.GetDailyKpisAsync("2026-03-08", cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tools.GetStoreDailyPerformanceAsync("2026-03-08", 1, cancellation.Token));
        Assert.Empty(service.Calls);
    }

    [Fact]
    public void BothToolsAndEveryModelParameterHaveDescriptions()
    {
        Assert.NotNull(typeof(ReportingTools).GetCustomAttribute<McpServerToolTypeAttribute>());
        var methods = typeof(ReportingTools).GetMethods().Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null).ToArray();
        Assert.Equal(2, methods.Length);
        foreach (var method in methods)
        {
            Assert.False(string.IsNullOrWhiteSpace(method.GetCustomAttribute<DescriptionAttribute>()?.Description));
            foreach (var parameter in method.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)))
                Assert.False(string.IsNullOrWhiteSpace(parameter.GetCustomAttribute<DescriptionAttribute>()?.Description));
        }
    }
}

internal sealed class ReportingClock : TimeProvider
{
    // March 9 UTC is still March 8 Eastern: future-date validation must use Eastern.
    public override DateTimeOffset GetUtcNow() => new(2026, 3, 9, 1, 0, 0, TimeSpan.Zero);
}

internal sealed class StubKpiService : IDailyKpiService
{
    public List<(DateOnly Date, CancellationToken Token)> Calls { get; } = [];
    public Exception? Failure { get; set; }
    public DailyKpiSummary Summary { get; } = new()
    {
        ReportingDate = new(2026, 3, 8),
        Revenue = 9999.23m,
        TransactionCount = 39,
        UnitsSold = 155,
        MvpSales = 543.21m,
        StoreResults = Enumerable.Range(1, 10).Select(id => new StoreDailyKpi
        {
            ShopId = id,
            ShopName = $"Shop {id}",
            Revenue = id * 37.13m,
            TransactionCount = id + 2,
            UnitsSold = id * 7,
            MvpSales = id * 13.27m
        }).ToArray()
    };

    public Task<DailyKpiSummary> GetDailyKpisAsync(DateOnly reportingDate, CancellationToken cancellationToken)
    {
        Calls.Add((reportingDate, cancellationToken));
        return Failure is null ? Task.FromResult(Summary) : Task.FromException<DailyKpiSummary>(Failure);
    }
}
