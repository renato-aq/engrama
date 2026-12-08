using System.Diagnostics;
using Engrama.Core;
using Engrama.Core.Notes;
using Engrama.Mcp.Tools;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

public sealed class SaveNoteToolTests : IAsyncLifetime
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
    public async Task The_tool_is_listed_as_a_non_destructive_write()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var tool = Assert.Single(tools, tool => tool.Name == "save_note");

        Assert.NotEqual(true, tool.ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.False(tool.ProtocolTool.Annotations?.DestructiveHint);
        Assert.False(tool.ProtocolTool.Annotations?.OpenWorldHint);
        Assert.Contains("\"title\"", tool.JsonSchema.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_instructions_suggest_the_sections_of_each_type()
    {
        Assert.Contains("- adr: Status, Context, Decision", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains("- note: free-form", _client.ServerInstructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_and_commits_a_note()
    {
        var result = await SaveAsync(new() { ["title"] = "Restoring a backup", ["type"] = "runbook", ["body"] = "## Steps\n", ["tags"] = new List<string> { "postgresql" } });

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("`runbooks/restoring-a-backup.md`", Text(result), StringComparison.Ordinal);
        Assert.StartsWith("---\ntitle: Restoring a backup\n", File.ReadAllText(Path.Combine(_factory.NotesPath, "runbooks/restoring-a-backup.md")), StringComparison.Ordinal);
        Assert.Equal("Add runbooks/restoring-a-backup.md\n", Git("log", "--format=%s"));
    }

    [Fact]
    public async Task Expected_failures_reach_the_assistant_with_their_message()
    {
        await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v1" });

        var conflict = await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v2" });
        var invalid = await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "recipe", ["body"] = "v2" });
        var notFound = await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v2", ["project"] = "nope" });

        Assert.True(conflict.IsError);
        Assert.Contains("`update_note`", Text(conflict), StringComparison.Ordinal);
        Assert.True(invalid.IsError);
        Assert.Contains("`type` has an unknown value", Text(invalid), StringComparison.Ordinal);
        Assert.True(notFound.IsError);
        Assert.Contains("The project `nope` does not exist", Text(notFound), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exceptions_reach_the_assistant_as_a_generic_message()
    {
        await using var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<INoteRepository, FailingNoteRepository>()));
        await using var client = await EngramaFactory.ConnectAsync(failing);

        var result = await client.CallToolAsync(
            "save_note",
            new Dictionary<string, object?> { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v1" },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(ToolResults.InternalErrorMessage, Text(result));
    }

    private Task<CallToolResult> SaveAsync(Dictionary<string, object?> arguments) =>
        _client.CallToolAsync("save_note", arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    private string Git(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git") { WorkingDirectory = _factory.NotesPath, RedirectStandardOutput = true };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }

    private sealed class FailingNoteRepository : INoteRepository
    {
        public Task<IReadOnlyList<NotePath>> ListAsync(CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> ReadAsync(NotePath path, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> CreateAsync(NotePath path, string content, string title, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> UpdateAsync(NotePath path, string content, string expectedRevision, string title, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");
    }
}
