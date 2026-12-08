using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

public sealed class SearchNotesToolTests : IAsyncLifetime
{
    private readonly EngramaFactory _factory = new();
    private McpClient _client = null!;

    public async ValueTask InitializeAsync() => _client = await _factory.ConnectAsync();

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Finds_a_saved_note_and_cites_its_path()
    {
        await CallAsync("save_note", new() { ["title"] = "Rotação de certificados", ["type"] = "runbook", ["body"] = "Renew with cert-manager." });

        var text = Text(await CallAsync("search_notes", new() { ["query"] = "rotacao cert-manager" }));

        Assert.Equal(
            $"1 note matches.\n\n1. runbooks/rotacao-de-certificados.md | Rotação de certificados | runbook | {DateTime.Now:yyyy-MM-dd}\n"
            + "   Matches 3 of 3 words: Renew with cert-manager.",
            text);
    }

    [Fact]
    public async Task Suggests_what_to_do_when_nothing_matches()
    {
        Assert.StartsWith("No notes match.", Text(await CallAsync("search_notes", new() { ["query"] = "anything" })), StringComparison.Ordinal);
    }

    private Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        _client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
