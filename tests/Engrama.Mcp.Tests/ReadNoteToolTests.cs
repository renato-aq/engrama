using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

public sealed class ReadNoteToolTests : IAsyncLifetime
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
    public async Task The_tool_is_listed_as_read_only()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(tools, tool => tool.Name == "read_note").ProtocolTool.Annotations?.ReadOnlyHint);
    }

    [Fact]
    public async Task Reads_a_saved_note_with_its_revision()
    {
        var saved = await CallAsync("save_note", new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "Steps" });
        var revision = Text(saved).Split("Revision: `")[1].TrimEnd('.', '`');

        var read = await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" });

        Assert.NotEqual(true, read.IsError);
        Assert.StartsWith($"Path: runbooks/deploy.md\nRevision: {revision}\n\n---\ntitle: Deploy\n", Text(read), StringComparison.Ordinal);
        Assert.EndsWith("\n\nSteps\n", Text(read), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("runbooks/missing.md", "There is no note")]
    [InlineData("../outside.md", "`..`")]
    [InlineData(".git/config.md", "start with a dot")]
    public async Task Failures_reach_the_assistant(string path, string expected)
    {
        var result = await CallAsync("read_note", new() { ["path"] = path });

        Assert.True(result.IsError);
        Assert.Contains(expected, Text(result), StringComparison.Ordinal);
    }

    private Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        _client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
