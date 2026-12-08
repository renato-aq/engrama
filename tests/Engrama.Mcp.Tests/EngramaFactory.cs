using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;
using Xunit;

namespace Engrama.Mcp.Tests;

/// <summary>
/// Runs the server in memory, with its notes in a temporary folder.
/// </summary>
public sealed class EngramaFactory : WebApplicationFactory<Program>
{
    public static readonly Uri Endpoint = new("http://localhost/mcp");

    public string NotesPath { get; } = Path.Combine(Path.GetTempPath(), "engrama-tests", Guid.NewGuid().ToString("N"));

    public Task<McpClient> ConnectAsync() => ConnectAsync(this);

    public static async Task<McpClient> ConnectAsync(WebApplicationFactory<Program> factory)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = Endpoint, TransportMode = HttpTransportMode.StreamableHttp },
            factory.CreateClient(),
            ownsHttpClient: true);

        return await McpClient.CreateAsync(transport, cancellationToken: TestContext.Current.CancellationToken);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Engrama:Notes:Path", NotesPath);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (Directory.Exists(NotesPath))
        {
            Directory.Delete(NotesPath, recursive: true);
        }
    }
}
