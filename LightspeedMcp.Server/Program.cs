using Azure.Core;
using Azure.Identity;
using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Data;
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
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RedactLoggedHeaders(_ => true);
builder.Services.AddScoped<IDataverseMetadataService, DataverseMetadataService>();
var app = builder.Build();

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

app.Run();
