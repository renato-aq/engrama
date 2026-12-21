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

    [Fact]
    public async Task Lists_the_backlinks_in_the_header_before_the_note()
    {
        await SaveAsync("Deploy", "runbook", "Steps");
        await SaveAsync("Weekly review", "meeting", "See [[Deploy]].");
        await SaveAsync("Card refunds", "note", "Before [[Deploy#Rollback]].");
        var note = File.ReadAllText(Path.Combine(_factory.NotesPath, "runbooks/deploy.md"));
        var revision = Text(await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" })).Split('\n')[1]["Revision: ".Length..];

        var text = Text(await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" }));

        Assert.Equal(
            $"Path: runbooks/deploy.md\nRevision: {revision}\n"
            + "Backlinks: 2 notes link here. Not part of the note.\n"
            + "- meetings/weekly-review.md | Weekly review\n"
            + "- notes/card-refunds.md | Card refunds\n"
            + "\n"
            + note,
            text);
        Assert.Equal(StoredRevision("runbooks/deploy.md"), revision);
    }

    [Fact]
    public async Task A_note_nobody_links_has_no_backlinks_section()
    {
        await SaveAsync("Deploy", "runbook", "Steps");

        var text = Text(await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" }));

        Assert.DoesNotContain("Backlinks", text, StringComparison.Ordinal);
        Assert.Matches("^Path: runbooks/deploy.md\nRevision: [0-9a-f]{16}\n\n---\n", text);
    }

    [Fact]
    public async Task Beyond_fifty_says_how_many_there_are()
    {
        await SaveAsync("Deploy", "runbook", "Steps");
        for (var index = 0; index < 52; index++)
        {
            await SaveAsync($"Link {index:D2}", "note", "[[Deploy]]");
        }

        var lines = Text(await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" })).Split('\n');

        Assert.Equal("Backlinks: 52 notes link here. Not part of the note. The first 50:", lines[2]);
        Assert.Equal("- notes/link-49.md | Link 49", lines[52]);
        Assert.Equal("", lines[53]);
    }

    // The note is everything after the first blank line, so the backlinks never reach update_note.
    [Fact]
    public async Task The_note_passed_back_to_update_note_holds_no_backlinks()
    {
        await SaveAsync("Deploy", "runbook", "Steps");
        await SaveAsync("Weekly review", "meeting", "See [[Deploy]].");
        var read = Text(await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" }));
        var revision = read.Split('\n')[1]["Revision: ".Length..];
        var note = read[(read.IndexOf("\n\n", StringComparison.Ordinal) + 2)..];

        var updated = await CallAsync("update_note", new() { ["path"] = "runbooks/deploy.md", ["content"] = note.Replace("Steps", "More steps", StringComparison.Ordinal), ["revision"] = revision });
        var whole = await CallAsync("update_note", new() { ["path"] = "runbooks/deploy.md", ["content"] = read, ["revision"] = StoredRevision("runbooks/deploy.md") });

        Assert.NotEqual(true, updated.IsError);
        var stored = File.ReadAllText(Path.Combine(_factory.NotesPath, "runbooks/deploy.md"));
        Assert.DoesNotContain("Backlinks", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("weekly-review", stored, StringComparison.Ordinal);
        Assert.StartsWith("---\ntitle: Deploy\n", stored, StringComparison.Ordinal);
        Assert.True(whole.IsError);
        Assert.Contains("must start with front matter", Text(whole), StringComparison.Ordinal);
    }

    // A real file without read permission elsewhere in the base costs only the backlinks.
    [Fact]
    public async Task A_note_that_cannot_be_read_elsewhere_only_costs_the_backlinks()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await SaveAsync("Deploy", "runbook", "Steps");
        await SaveAsync("Weekly review", "meeting", "See [[Deploy]].");
        var locked = Path.Combine(_factory.NotesPath, "meetings/weekly-review.md");
        File.SetUnixFileMode(locked, UnixFileMode.None);

        try
        {
            // Root reads any file, so there is nothing to show then.
            if (CanRead(locked))
            {
                return;
            }

            var text = Text(await CallAsync("read_note", new() { ["path"] = "runbooks/deploy.md" }));

            Assert.Matches(
                "^Path: runbooks/deploy.md\nRevision: [0-9a-f]{16}\n"
                + "Backlinks: could not be listed, because another note of the knowledge base could not be read. Not part of the note.\n\n"
                + "---\ntitle: Deploy\n",
                text);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static bool CanRead(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task SaveAsync(string title, string type, string body)
    {
        var result = await CallAsync("save_note", new() { ["title"] = title, ["type"] = type, ["body"] = body });
        Assert.NotEqual(true, result.IsError);
    }

    private string StoredRevision(string path) =>
        Engrama.Core.Notes.StoredNote.RevisionOf(File.ReadAllText(Path.Combine(_factory.NotesPath, path)));

    private Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        _client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
