using System.ComponentModel;
using LightspeedMcp.Server.Models;
using LightspeedMcp.Server.Services;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace LightspeedMcp.Server.McpTools;

[McpServerToolType]
public sealed class ReportingTools(IDailyKpiService dailyKpiService, TimeProvider timeProvider)
{
    [McpServerTool(Name = "get_daily_kpis", ReadOnly = true, Destructive = false, UseStructuredContent = true)]
    [Description("Returns daily retail KPIs for all stores for one Eastern Time reporting date. KPIs include revenue, distinct completed non-voided transactions, units sold, UPT, ATV, MVP sales, and MVP percentage. Traffic and conversion are unavailable and are returned as null.")]
    public Task<DailyKpiSummary> GetDailyKpisAsync(
        [Description("Required Eastern Time reporting date in YYYY-MM-DD format, from 2020-01-01 through the current Eastern date.")] string reportingDate,
        CancellationToken cancellationToken)
    {
        var date = ValidateDate(reportingDate);
        return GetSummaryAsync(date, cancellationToken);
    }

    [McpServerTool(Name = "get_store_daily_performance", ReadOnly = true, Destructive = false, UseStructuredContent = true)]
    [Description("Returns daily retail performance for one shop and one Eastern Time reporting date. Use the numeric Lightspeed shop ID. Results include revenue, transactions, units, UPT, ATV, MVP sales, and MVP percentage. Traffic and conversion are unavailable and are returned as null.")]
    public async Task<StoreDailyPerformance> GetStoreDailyPerformanceAsync(
        [Description("Required Eastern Time reporting date in YYYY-MM-DD format, from 2020-01-01 through the current Eastern date.")] string reportingDate,
        [Description("Required positive whole-number Lightspeed shop ID.")] long shopId,
        CancellationToken cancellationToken)
    {
        var date = ValidateDate(reportingDate);
        if (shopId <= 0) throw new McpException("shopId must be a positive whole number.");

        var summary = await GetSummaryAsync(date, cancellationToken);
        var store = summary.StoreResults.FirstOrDefault(store => store.ShopId == shopId);
        return new StoreDailyPerformance
        {
            Found = store is not null,
            Message = store is null ? "No shop with the requested ID was found." : "Daily shop performance is available.",
            ReportingDate = date,
            ShopId = shopId,
            ShopName = store?.ShopName,
            Revenue = store?.Revenue,
            TransactionCount = store?.TransactionCount,
            UnitsSold = store?.UnitsSold,
            Upt = store?.Upt,
            Atv = store?.Atv,
            MvpSales = store?.MvpSales,
            MvpPercentage = store?.MvpPercentage,
            Traffic = store?.Traffic,
            ConversionRate = store?.ConversionRate
        };
    }

    private DateOnly ValidateDate(string reportingDate)
    {
        // Reuse the Phase 4 DateOnly.TryParseExact and Eastern-date range validation.
        if (!ReportingDate.TryParse(reportingDate, timeProvider.GetUtcNow(), out var date))
            throw new McpException("reportingDate must use YYYY-MM-DD and be between 2020-01-01 and the current Eastern date.");
        return date;
    }

    private async Task<DailyKpiSummary> GetSummaryAsync(DateOnly date, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await dailyKpiService.GetDailyKpisAsync(date, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Never pass through upstream exception messages or inner exceptions to MCP.
            throw new McpException("Daily reporting is temporarily unavailable. Please try again later.");
        }
    }
}
