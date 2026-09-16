using System.Text.Json;
using LightspeedMcp.Server.McpTools;
using LightspeedMcp.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace LightspeedMcp.Server.Tests;

public sealed class McpDiscoveryTests
{
    [Fact]
    public async Task StreamableHttpDiscoversExactlyTwoToolsAndInvokesStructuredResponses()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var service = new StubKpiService();
        builder.Services.AddSingleton<IDailyKpiService>(service);
        builder.Services.AddSingleton<TimeProvider>(new ReportingClock());
        builder.Services.AddMcpServer().WithHttpTransport().WithToolsFromAssembly(typeof(ReportingTools).Assembly,
            new JsonSerializerOptions(ModelContextProtocol.McpJsonUtilities.DefaultOptions)
            {
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never
            });
        await using var app = builder.Build();
        app.MapMcp("/mcp");
        await app.StartAsync(timeout.Token);
        try
        {
            await using var transport = new HttpClientTransport(new()
            {
                Endpoint = new Uri(app.Urls.Single() + "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp
            });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
            Assert.Equal(new[] { "get_daily_kpis", "get_store_daily_performance" }, tools.Select(t => t.Name).Order().ToArray());
            foreach (var tool in tools)
            {
                Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint);
                Assert.False(tool.ProtocolTool.Annotations?.DestructiveHint);
                var schema = tool.ProtocolTool.InputSchema;
                var expected = tool.Name == "get_daily_kpis" ? new[] { "reportingDate" } : new[] { "reportingDate", "shopId" };
                Assert.Equal(expected, schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order().ToArray());
                Assert.Equal(expected, schema.GetProperty("required").EnumerateArray().Select(p => p.GetString()).Order().ToArray());
            }

            var daily = await client.CallToolAsync("get_daily_kpis", new Dictionary<string, object?> { ["reportingDate"] = "2026-03-08" }, cancellationToken: timeout.Token);
            Assert.NotEqual(true, daily.IsError);
            var dailyJson = JsonSerializer.SerializeToElement(daily.StructuredContent);
            Assert.Equal(10, dailyJson.GetProperty("storeResults").GetArrayLength());
            Assert.Equal(service.Summary.Revenue, dailyJson.GetProperty("revenue").GetDecimal());
            Assert.Equal(JsonValueKind.Null, dailyJson.GetProperty("traffic").ValueKind);
            Assert.Equal(JsonValueKind.Null, dailyJson.GetProperty("conversionRate").ValueKind);

            var store = await client.CallToolAsync("get_store_daily_performance", new Dictionary<string, object?> { ["reportingDate"] = "2026-03-08", ["shopId"] = 2 }, cancellationToken: timeout.Token);
            Assert.NotEqual(true, store.IsError);
            var storeJson = JsonSerializer.SerializeToElement(store.StructuredContent);
            Assert.True(storeJson.GetProperty("found").GetBoolean());
            Assert.Equal(service.Summary.StoreResults[1].Upt, storeJson.GetProperty("upt").GetDecimal());
            Assert.Equal(JsonValueKind.Null, storeJson.GetProperty("traffic").ValueKind);
            Assert.Equal(2, service.Calls.Count);

            var invalid = await client.CallToolAsync("get_daily_kpis", new Dictionary<string, object?> { ["reportingDate"] = "bad" }, cancellationToken: timeout.Token);
            Assert.True(invalid.IsError);
            Assert.Contains("YYYY-MM-DD", Assert.IsType<TextContentBlock>(Assert.Single(invalid.Content)).Text);
            service.Failure = new InvalidOperationException("sensitive upstream details");
            var failed = await client.CallToolAsync("get_daily_kpis", new Dictionary<string, object?> { ["reportingDate"] = "2026-03-08" }, cancellationToken: timeout.Token);
            Assert.True(failed.IsError);
            Assert.DoesNotContain("sensitive", JsonSerializer.Serialize(failed));
        }
        finally { await app.StopAsync(CancellationToken.None); }
    }
}
