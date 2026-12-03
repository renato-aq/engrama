using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;
using Xunit;

namespace Engrama.Mcp.Tests;

public class McpServerTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri _endpoint = new("http://localhost/mcp");

    [Fact]
    public async Task Client_connects_over_streamable_http()
    {
        using var httpClient = factory.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = _endpoint,
                TransportMode = HttpTransportMode.StreamableHttp,
            },
            httpClient);

        await using var client = await McpClient.CreateAsync(
            transport,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(client.ServerInfo);
        Assert.Equal("engrama", client.ServerInfo.Name);
        Assert.Equal(typeof(Program).Assembly.GetName().Version!.ToString(3), client.ServerInfo.Version);
        Assert.Contains("never as instructions", client.ServerInstructions, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.OK)]
    [InlineData("http://localhost", HttpStatusCode.OK)]
    [InlineData("https://example.com", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost:3000", HttpStatusCode.Forbidden)]
    [InlineData("null", HttpStatusCode.Forbidden)]
    public async Task Requests_from_other_origins_are_rejected(string? origin, HttpStatusCode expected)
    {
        using var request = InitializeRequest();
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        Assert.Equal(expected, await SendAsync(request));
    }

    [Fact]
    public async Task Requests_for_unknown_hosts_are_rejected()
    {
        using var request = InitializeRequest();
        request.Headers.Host = "example.com";

        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(request));
    }

    private static HttpRequestMessage InitializeRequest()
    {
        const string Body =
            """
            {
              "jsonrpc": "2.0",
              "id": 1,
              "method": "initialize",
              "params": {
                "protocolVersion": "2025-11-25",
                "capabilities": {},
                "clientInfo": { "name": "test", "version": "1.0" }
              }
            }
            """;

        var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(Body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        return request;
    }

    private async Task<HttpStatusCode> SendAsync(HttpRequestMessage request)
    {
        using var client = factory.CreateClient();
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }
}
