using System.Net;
using System.Text;
using Azure.Core;
using LightspeedMcp.Server.Configuration;
using LightspeedMcp.Server.Data;
using Microsoft.Extensions.Options;

namespace LightspeedMcp.Server.Tests;

public sealed class DataversePagingTests
{
    [Theory]
    [InlineData("http://fredev.crm.dynamics.com/api/data/v9.2/sales")]
    [InlineData("https://evil.example/api/data/v9.2/sales")]
    [InlineData("https://fredev.crm.dynamics.com.evil.example/api/data/v9.2/sales")]
    [InlineData("https://fredev.crm.dynamics.com/api/data/v9.1/sales")]
    [InlineData("https://fredev.crm.dynamics.com:444/api/data/v9.2/sales")]
    [InlineData("https://user@fredev.crm.dynamics.com/api/data/v9.2/sales")]
    [InlineData("https://fredev.crm.dynamics.com/api/data/v9.2/sales#fragment")]
    [InlineData("https://fredev.crm.dynamics.com/api/data/v9.2/%252e%252e/secrets")]
    [InlineData("/api/data/v9.2/sales")]
    public void RejectsUntrustedNextLink(string link) => Assert.Throws<DataverseException>(() => DataverseLinkValidator.Validate(link));

    [Fact]
    public async Task FollowsEveryPageWithHeadersAndFreshTokenRequest()
    {
        var credential = new Credential();
        var handler = new Handler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://fredev.crm.dynamics.com/api/data/v9.2/") };
        var client = new DataverseClient(http, credential, Options.Create(new DataverseOptions { EnvironmentUrl = "https://fredev.crm.dynamics.com" }));
        var records = await client.GetRecordsAsync<Row>("verified_entityset", "Id", "Name eq 'a b'", CancellationToken.None);
        Assert.Equal(new[] { 1, 2 }, records.Select(r => r.Id));
        Assert.Equal(2, credential.Calls);
        Assert.Equal("?$select=Id&$filter=Name%20eq%20%27a%20b%27", handler.Uris[0].Query);
        Assert.Equal("?$skiptoken=opaque%2Bvalue", handler.Uris[1].Query);
    }

    [Fact]
    public async Task UntrustedNextLinkIsRejectedBeforeSending()
    {
        var handler = new Handler { NextLink = "https://evil.example/api/data/v9.2/sales" };
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://fredev.crm.dynamics.com/api/data/v9.2/") };
        var client = new DataverseClient(http, new Credential(), Options.Create(new DataverseOptions { EnvironmentUrl = "https://fredev.crm.dynamics.com" }));
        await Assert.ThrowsAsync<DataverseException>(() => client.GetRecordsAsync<Row>("verified_entityset", "Id", null, CancellationToken.None));
        Assert.Single(handler.Uris);
    }

    public sealed record Row(int Id);
    private sealed class Credential : TokenCredential
    {
        public int Calls { get; private set; }
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) => throw new NotSupportedException();
        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal("https://fredev.crm.dynamics.com/.default", Assert.Single(requestContext.Scopes));
            Calls++;
            return ValueTask.FromResult(new AccessToken(string.Empty, DateTimeOffset.UtcNow.AddMinutes(5)));
        }
    }
    private sealed class Handler : HttpMessageHandler
    {
        public List<Uri> Uris { get; } = [];
        public string NextLink { get; init; } = "https://fredev.crm.dynamics.com/api/data/v9.2/verified_entityset?$skiptoken=opaque%2Bvalue";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uris.Add(request.RequestUri!);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Contains("odata.maxpagesize=5000", request.Headers.GetValues("Prefer"));
            Assert.Equal("null", Assert.Single(request.Headers.GetValues("If-None-Match")));
            var body = Uris.Count == 1 ? $$"""{"value":[{"Id":1}],"@odata.nextLink":"{{NextLink}}"}""" : """{"value":[{"Id":2}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
