using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using Azure.Core;
using Azure.Identity;
using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Data;
using LightspeedMcp.Server.Services;
using Microsoft.Extensions.Options;

var settings = new DataverseOptions
{
    EnvironmentUrl = "https://fredev.crm.dynamics.com",
    ApiVersion = "v9.2",
    Tables = new()
    {
        ["Sale"] = "cr9b1_sale",
        ["SaleLine"] = "cr9b1_saleline",
        ["Shop"] = "cr9b1_shop",
        ["Product"] = "cr9b1_product",
        ["Employee"] = "cr9b1_employee",
        ["EmployeeCheckIn"] = "cr9b1_employeecheckin"
    }
};
Check(!settings.Validate(new ValidationContext(settings)).Any(), "Valid configuration");
settings.EnvironmentUrl = "https://example.com/path?query=value";
Check(settings.Validate(new ValidationContext(settings)).Any(), "Reject URL paths and queries");
settings.EnvironmentUrl = "https://fredev.crm.dynamics.com";
settings.Tables["Sale"] = "sale')?$select=Secret";
Check(settings.Validate(new ValidationContext(settings)).Any(), "Reject query injection in configuration");
settings.Tables["Sale"] = "cr9b1_sale";

var credential = new CheckCredential();
var handler = new CheckHandler();
using var http = new HttpClient(handler)
{
    BaseAddress = new Uri("https://fredev.crm.dynamics.com/api/data/v9.2/")
};
var client = new DataverseClient(http, credential, Options.Create(settings));
var service = new DataverseMetadataService(client, Options.Create(settings));
var result = await service.DiagnoseAsync(CancellationToken.None);
Check(result.Connected && result.Tables.Count == 6 && result.Tables.All(t => t.Error is null), "Six metadata lookups");
Check(credential.Calls == 6 && handler.Calls == 6, "Token requested for every request");

handler.Status = HttpStatusCode.Forbidden;
handler.Body = "{\"error\":{\"code\":\"0x80040220\",\"message\":\"sensitive upstream detail\"}}";
var error = await client.GetTableMetadataAsync("cr9b1_sale", CancellationToken.None);
Check(error.Error is { Code: "0x80040220", StatusCode: 403 }
    && !error.Error.Message.Contains("sensitive"), "Sanitize Dataverse errors");
handler.Body = "<html>unexpected proxy response</html>";
error = await client.GetTableMetadataAsync("cr9b1_sale", CancellationToken.None);
Check(error.Error?.Code == "DataverseRequestFailed", "Handle non-JSON errors");
handler.Body = "{\"error\":{\"code\":\"sensitive arbitrary code\"}}";
error = await client.GetTableMetadataAsync("cr9b1_sale", CancellationToken.None);
Check(error.Error?.Code == "DataverseRequestFailed", "Reject arbitrary error codes");
handler.Status = HttpStatusCode.OK;
handler.Body = "{}";
error = await client.GetTableMetadataAsync("cr9b1_sale", CancellationToken.None);
Check(error.Error?.Code == "InvalidMetadata", "Reject incomplete success responses");
handler.Body = "not json";
error = await client.GetTableMetadataAsync("cr9b1_sale", CancellationToken.None);
Check(error.Error?.Code == "InvalidMetadata", "Reject malformed success responses");
credential.Fail = true;
error = await client.GetTableMetadataAsync("cr9b1_sale", CancellationToken.None);
Check(error.Error?.Code == "AuthenticationFailed" && !error.Error.Message.Contains("sensitive"), "Sanitize authentication failures");
credential.Fail = false;

try
{
    await client.GetTableMetadataAsync("arbitrary_table", CancellationToken.None);
    throw new Exception("Unconfigured table accepted");
}
catch (ArgumentException) { }
using var cancellation = new CancellationTokenSource();
cancellation.Cancel();
try
{
    await service.DiagnoseAsync(cancellation.Token);
    throw new Exception("Cancellation ignored");
}
catch (OperationCanceledException) { }
Console.WriteLine("All diagnostic checks passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception(description);
}

sealed class CheckCredential : TokenCredential
{
    public int Calls { get; private set; }
    public bool Fail { get; set; }
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Only asynchronous token requests are supported.");

    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Fail) throw new CredentialUnavailableException("sensitive authentication detail");
        if (!requestContext.Scopes.SequenceEqual(new[] { "https://fredev.crm.dynamics.com/.default" }))
            throw new Exception("Unexpected token scope");
        Calls++;
        // An empty token is sufficient for this in-memory handler; no credential is stored.
        return ValueTask.FromResult(new AccessToken(string.Empty, DateTimeOffset.UtcNow.AddMinutes(5)));
    }
}

sealed class CheckHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public string? Body { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        if (request.Method != HttpMethod.Get || request.Headers.Authorization?.Scheme != "Bearer"
            || request.Headers.Accept.Single().MediaType != "application/json"
            || request.Headers.GetValues("OData-Version").Single() != "4.0"
            || request.Headers.GetValues("OData-MaxVersion").Single() != "4.0"
            || request.Headers.GetValues("If-None-Match").Single() != "null")
            throw new Exception("Unexpected request method or headers");
        var uri = Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri);
        if (!uri.StartsWith("https://fredev.crm.dynamics.com/api/data/v9.2/EntityDefinitions(LogicalName='")
            || !uri.EndsWith("')?$select=LogicalName,EntitySetName,PrimaryIdAttribute"))
            throw new Exception("Unexpected metadata request URL");
        var name = uri.Split('\'')[1];
        var json = Body ?? $$"""{"LogicalName":"{{name}}","EntitySetName":"{{name}}s","PrimaryIdAttribute":"{{name}}id"}""";
        return Task.FromResult(new HttpResponseMessage(Status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
    }
}
