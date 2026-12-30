using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

public sealed class ListNotesToolTests : IAsyncLifetime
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
    public async Task Lists_saved_notes_and_notes_written_by_hand()
    {
        await CallAsync("save_note", new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "Steps", ["tags"] = new List<string> { "kubernetes" } });
        Directory.CreateDirectory(Path.Combine(_factory.NotesPath, "inbox"));
        await File.WriteAllTextAsync(Path.Combine(_factory.NotesPath, "inbox", "idea.md"), "Idea", TestContext.Current.CancellationToken);

        var all = Text(await CallAsync("list_notes", []));
        var runbooks = Text(await CallAsync("list_notes", new() { ["type"] = "runbook" }));

        Assert.Equal(
            $"2 notes match.\n\n- inbox/idea.md | idea | no valid front matter\n- runbooks/deploy.md | Deploy | runbook | {DateTime.Now:yyyy-MM-dd} | tags: kubernetes",
            all);
        Assert.StartsWith("1 note matches.", runbooks, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Filters_by_reference_type()
    {
        await CallAsync("save_note", new() { ["title"] = "Ledger tables", ["type"] = "reference", ["body"] = "## Summary" });
        await CallAsync("save_note", new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "Steps" });

        var text = Text(await CallAsync("list_notes", new() { ["type"] = "reference" }));

        Assert.Equal($"1 note matches.\n\n- references/ledger-tables.md | Ledger tables | reference | {DateTime.Now:yyyy-MM-dd}", text);
    }

    [Fact]
    public async Task Filters_by_plan()
    {
        await CallAsync("save_note", new() { ["title"] = "Learn RAG", ["type"] = "plan", ["body"] = "## Goal" });
        await CallAsync("save_note", new() { ["title"] = "001 Chunking", ["type"] = "spec", ["body"] = "## Goal", ["plan"] = "learn-rag" });
        await CallAsync("save_note", new() { ["title"] = "Other", ["type"] = "plan", ["body"] = "## Goal" });

        var text = Text(await CallAsync("list_notes", new() { ["plan"] = "learn-rag" }));

        Assert.Equal(
            $"2 notes match.\n\n- plans/learn-rag/plan.md | Learn RAG | plan | {DateTime.Now:yyyy-MM-dd}\n"
            + $"- plans/learn-rag/specs/001-chunking.md | 001 Chunking | spec | {DateTime.Now:yyyy-MM-dd}",
            text);
    }

    [Theory]
    [InlineData("list_notes")]
    [InlineData("search_notes")]
    public async Task The_filters_include_plans_and_specs(string name)
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var schema = Assert.Single(tools, tool => tool.Name == name).JsonSchema.GetRawText();

        Assert.Contains("\"plan\"", schema, StringComparison.Ordinal);
        Assert.Contains("Only the plan with this folder name and its specs", schema, StringComparison.Ordinal);
        Assert.Contains("study, reference, note, wiki, project, plan or spec", schema, StringComparison.Ordinal);
    }

    // ADR-010, rule 12.
    [Fact]
    public async Task Filters_by_project_kind()
    {
        await CallAsync("save_note", new() { ["title"] = "Run a marathon", ["type"] = "project", ["body"] = "## Goal", ["kind"] = "goal" });
        await CallAsync("save_note", new() { ["title"] = "Shoes", ["type"] = "note", ["body"] = "x", ["project"] = "run-a-marathon" });
        await CallAsync("save_note", new() { ["title"] = "Payments", ["type"] = "project", ["body"] = "## Overview" });

        var goals = Text(await CallAsync("list_notes", new() { ["kind"] = "goal" }));
        var goalProjects = Text(await CallAsync("list_notes", new() { ["kind"] = "goal", ["type"] = "project" }));
        var unknown = await CallAsync("list_notes", new() { ["kind"] = "personal" });

        Assert.Equal(
            $"2 notes match.\n\n- projects/run-a-marathon/notes/shoes.md | Shoes | note | {DateTime.Now:yyyy-MM-dd}\n"
            + $"- projects/run-a-marathon/overview-run-a-marathon.md | Run a marathon | project | {DateTime.Now:yyyy-MM-dd}",
            goals);
        Assert.StartsWith("1 note matches.\n\n- projects/run-a-marathon/overview-run-a-marathon.md", goalProjects, StringComparison.Ordinal);
        Assert.True(unknown.IsError);
        Assert.Contains("`kind` has an unknown value", Text(unknown), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Says_when_nothing_matches()
    {
        Assert.Equal("No notes match.", Text(await CallAsync("list_notes", [])));
    }

    // ADR-012, rule 18: there is no group filter, so the folder filter has to say it.
    [Fact]
    public async Task The_folder_filter_says_how_to_list_a_group()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var schema = Assert.Single(tools, tool => tool.Name == "list_notes").JsonSchema;

        var description = schema.GetProperty("properties").GetProperty("folder").GetProperty("description").GetString();

        Assert.Contains("projects/<group> lists the notes of all its projects", description, StringComparison.Ordinal);
    }

    private Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        _client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
