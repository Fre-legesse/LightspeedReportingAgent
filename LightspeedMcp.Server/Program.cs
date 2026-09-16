using Azure.Core;
using Azure.Identity;
using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Data;
using LightspeedMcp.Server.McpTools;
using LightspeedMcp.Server.Services;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOptions<DataverseOptions>()
    .Bind(builder.Configuration.GetSection(DataverseOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton<TokenCredential, AzureCliCredential>();
builder.Services.AddHttpClient<IDataverseClient, DataverseClient>((services, client) =>
{
    var options = services.GetRequiredService<IOptions<DataverseOptions>>().Value;
    client.BaseAddress = new Uri($"{options.EnvironmentUrl.TrimEnd('/')}/api/data/{options.ApiVersion}/");
    client.Timeout = TimeSpan.FromSeconds(30);
    client.MaxResponseContentBufferSize = 32 * 1024 * 1024;
})
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RedactLoggedHeaders(_ => true);
builder.Services.AddScoped<IDataverseMetadataService, DataverseMetadataService>();
builder.Services.AddScoped<IDailyKpiRepository, DailyKpiRepository>();
builder.Services.AddScoped<IDailyKpiService, DailyKpiService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly(typeof(ReportingTools).Assembly,
        new System.Text.Json.JsonSerializerOptions(ModelContextProtocol.McpJsonUtilities.DefaultOptions)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never
        });
var app = builder.Build();

// Phase 5 is local development only. Production authentication is a later phase.
if (app.Environment.IsDevelopment())
{
    app.UseWhen(context => context.Request.Path.StartsWithSegments("/mcp"), branch =>
        branch.Use(async (context, next) =>
        {
            var remote = context.Connection.RemoteIpAddress;
            var host = context.Request.Host.Host;
            if (remote is null || !System.Net.IPAddress.IsLoopback(remote)
                || !(host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host is "127.0.0.1" or "[::1]" or "::1"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next(context);
        }));
    app.MapMcp("/mcp");
}

app.MapGet("/", () => "Hello World!");
app.MapGet("/health", () => Results.Ok(new
{
    status = "Healthy",
    service = "Lightspeed MCP Server"
}));

app.MapGet("/diagnostics/dataverse", async (
    IDataverseMetadataService metadataService, CancellationToken cancellationToken) =>
{
    var result = await metadataService.DiagnoseAsync(cancellationToken);
    return Results.Json(result, statusCode: result.Connected
        ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});

app.MapGet("/diagnostics/daily-kpis", async (HttpRequest request, IDailyKpiService service,
    TimeProvider timeProvider, CancellationToken cancellationToken) =>
{
    var dates = request.Query["date"];
    if (dates.Count != 1 || !ReportingDate.TryParse(dates[0], timeProvider.GetUtcNow(), out var date))
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid reporting date",
            detail: "Provide one date in YYYY-MM-DD format, from 2020-01-01 through the current Eastern date.");
    try
    {
        return Results.Ok(await service.GetDailyKpisAsync(date, cancellationToken));
    }
    catch (DataverseException ex)
    {
        return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Dataverse reporting unavailable", detail: ex.Message,
            extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
    }
});

app.Run();
