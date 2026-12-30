using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

public sealed class UpdateNoteToolTests : IAsyncLifetime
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
    public async Task A_repeated_title_is_merged_through_read_and_update()
    {
        await CallAsync("save_note", new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "Old steps" });
        var conflict = await CallAsync("save_note", new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "New steps" });
        Assert.True(conflict.IsError);

        var read = Text(await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" }));
        var revision = read.Split('\n')[1]["Revision: ".Length..];
        var content = read[(read.IndexOf("\n\n", StringComparison.Ordinal) + 2)..].Replace("Old steps", "Old steps\n\nNew steps", StringComparison.Ordinal);

        var updated = await CallAsync("update_note", new() { ["path"] = "runbooks/deploy.md", ["content"] = content, ["revision"] = revision });
        var stale = await CallAsync("update_note", new() { ["path"] = "runbooks/deploy.md", ["content"] = content + "more", ["revision"] = revision });

        Assert.NotEqual(true, updated.IsError);
        Assert.Equal(content, File.ReadAllText(Path.Combine(_factory.NotesPath, "runbooks/deploy.md")));
        Assert.Equal("Update runbooks/deploy.md\nAdd runbooks/deploy.md\n", _factory.Git("log", "--format=%s"));
        Assert.True(stale.IsError);
        Assert.Contains("changed after you read it", Text(stale), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_plan_of_a_spec_cannot_change()
    {
        await CallAsync("save_note", new() { ["title"] = "Learn RAG", ["type"] = "plan", ["body"] = "## Goal" });
        await CallAsync("save_note", new() { ["title"] = "001 Chunking", ["type"] = "spec", ["body"] = "## Goal", ["plan"] = "learn-rag" });
        const string SpecPath = "plans/learn-rag/specs/001-chunking.md";

        var read = Text(await CallAsync("read_note", new() { ["path"] = SpecPath }));
        var revision = read.Split('\n')[1]["Revision: ".Length..];
        var content = read[(read.IndexOf("\n\n", StringComparison.Ordinal) + 2)..].Replace("plan: learn-rag", "plan: other", StringComparison.Ordinal);

        var result = await CallAsync("update_note", new() { ["path"] = SpecPath, ["content"] = content, ["revision"] = revision });

        Assert.True(result.IsError);
        Assert.Contains("`plan` must stay `learn-rag`", Text(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tool_is_listed_as_destructive()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(tools, tool => tool.Name == "update_note").ProtocolTool.Annotations?.DestructiveHint);
    }

    [Fact]
    public async Task The_tool_asks_to_keep_the_plan()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var schema = Assert.Single(tools, tool => tool.Name == "update_note").JsonSchema.GetRawText();

        Assert.Contains("Keep the path, type, project, plan and created date.", schema, StringComparison.Ordinal);
    }

    // ADR-013, rules 10 and 17, and ADR-014, rule 1.
    [Fact]
    public async Task The_tool_says_that_the_category_of_a_wiki_page_does_not_change()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var description = Assert.Single(tools, tool => tool.Name == "update_note").Description.ReplaceLineEndings(" ");

        Assert.Contains("The category of a wiki page does not change", description, StringComparison.Ordinal);
        Assert.Contains("<category>/<subject>/overview-<subject>.md", description, StringComparison.Ordinal);
        Assert.Contains("only category tag is the one of its folder", description, StringComparison.Ordinal);
    }

    private Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        _client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
