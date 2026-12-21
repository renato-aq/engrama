using System.Diagnostics;
using Engrama.Infrastructure.Git;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Client;
using Xunit;

namespace Engrama.Mcp.Tests;

/// <summary>
/// Runs the server in memory, with its notes in a temporary folder.
/// </summary>
public sealed class EngramaFactory : WebApplicationFactory<Program>
{
    public static readonly Uri Endpoint = new("http://localhost/mcp");

    /// <summary>
    /// More configuration, such as the name of the knowledge base. The path is always <see cref="NotesPath"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();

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

    public string Git(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git") { WorkingDirectory = NotesPath, RedirectStandardOutput = true };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }

    // A host setting, because the server reads its configuration while Program builds it, before sources
    // added with ConfigureAppConfiguration apply. It wins over an exported Engrama__Notes__Path.
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.UseSetting("Engrama:Notes:Path", NotesPath);
    }

    // The server falls back to ~/engrama-notes, so the path is checked before the host starts and initializes
    // the repository. A test whose configuration does not reach the server fails instead of writing elsewhere.
    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = builder.Build();
        var path = host.Services.GetRequiredService<NoteRepositoryOptions>().Path;

        if (path != NotesPath)
        {
            host.Dispose();
            throw new InvalidOperationException($"The tests would store notes in {path} instead of {NotesPath}.");
        }

        host.Start();
        return host;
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
