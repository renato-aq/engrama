using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

// ADR-008, rule 14: what save_note and update_note say about links, and read_note returning the file as is.
public sealed class LinkToolTests : IAsyncLifetime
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
    public async Task Saving_reports_rewritten_unresolved_and_ambiguous_links_then_the_waiting_notes()
    {
        await SaveAsync("Payments Gateway", "project", "## Overview");
        await SaveAsync("Billing", "project", "## Overview");
        await SaveAsync("Deploy", "runbook", "## Steps", "payments-gateway");
        await SaveAsync("Deploy", "runbook", "## Steps", "billing");

        var review = await SaveAsync("Weekly review", "meeting", "See [[Payments Gateway]], [[Deploy#Rollback]] and [[Card refunds]].");
        var refunds = await SaveAsync("Card refunds", "note", "No links.");

        Assert.Matches(
            "^Saved the note at `meetings/weekly-review.md`. Revision: `[0-9a-f]{16}`.\n\n"
            + @"Links stored by path, so the saved text differs from what you sent:\n"
            + @"- \[\[Payments Gateway]] is stored as \[\[projects/payments-gateway/overview-payments-gateway\|Payments Gateway]]\n\n"
            + @"Unresolved links, kept as written. Create the missing note, or correct the title or path, then write this note again:\n"
            + @"- \[\[Card refunds]]\n\n"
            + @"Ambiguous links, kept as written because several notes have that title. Write each one by path instead, choosing one of:\n"
            + @"- \[\[Deploy#Rollback]]: \[\[projects/billing/runbooks/deploy#Rollback\|Deploy]] or \[\[projects/payments-gateway/runbooks/deploy#Rollback\|Deploy]]$",
            review);
        Assert.Matches(
            "^Saved the note at `notes/card-refunds.md`. Revision: `[0-9a-f]{16}`.\n\n"
            + @"Notes with links that were waiting for this note. Write each one again with read_note and update_note to resolve them:\n"
            + @"- meetings/weekly-review.md$",
            refunds);
    }

    [Fact]
    public async Task A_note_without_links_gets_one_line()
    {
        Assert.Matches("^Saved the note at `notes/plain.md`. Revision: `[0-9a-f]{16}`.$", await SaveAsync("Plain", "note", "No links."));
    }

    [Fact]
    public async Task Updating_reports_the_links_it_rewrote_and_the_revision_is_the_stored_one()
    {
        await SaveAsync("Deploy", "runbook", "## Steps");
        await SaveAsync("Plain", "note", "No links.");
        var (revision, content) = await ReadAsync("notes/plain.md");

        var updated = Text(await CallAsync("update_note", new() { ["path"] = "notes/plain.md", ["content"] = content.Replace("No links.", "See [[deploy]].", StringComparison.Ordinal), ["revision"] = revision }));
        var (storedRevision, stored) = await ReadAsync("notes/plain.md");

        Assert.Equal(
            $"Updated the note at `notes/plain.md`. Revision: `{storedRevision}`.\n\n"
            + "Links stored by path, so the saved text differs from what you sent:\n"
            + "- [[deploy]] is stored as [[runbooks/deploy|Deploy]]",
            updated);
        Assert.EndsWith("See [[runbooks/deploy|Deploy]].\n", stored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reading_returns_the_file_as_it_is()
    {
        await SaveAsync("Deploy", "runbook", "## Steps");
        Directory.CreateDirectory(Path.Combine(_factory.NotesPath, "inbox"));
        await File.WriteAllTextAsync(Path.Combine(_factory.NotesPath, "inbox", "idea.md"), "See [[Deploy]].", TestContext.Current.CancellationToken);

        var (_, content) = await ReadAsync("inbox/idea.md");

        Assert.Equal("See [[Deploy]].", content);
    }

    [Fact]
    public async Task The_instructions_and_descriptions_explain_how_to_link()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("Link the notes that a note mentions: [[Note title]]", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains("so the saved text differs from what you sent", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains("Engrama stores each link by path", Assert.Single(tools, tool => tool.Name == "save_note").JsonSchema.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("Keep stored links", Assert.Single(tools, tool => tool.Name == "update_note").JsonSchema.GetRawText(), StringComparison.Ordinal);
    }

    private async Task<string> SaveAsync(string title, string type, string body, string? project = null)
    {
        var arguments = new Dictionary<string, object?> { ["title"] = title, ["type"] = type, ["body"] = body };
        if (project is not null)
        {
            arguments["project"] = project;
        }

        var result = await CallAsync("save_note", arguments);
        Assert.NotEqual(true, result.IsError);
        return Text(result);
    }

    private async Task<(string Revision, string Content)> ReadAsync(string path)
    {
        var read = Text(await CallAsync("read_note", new() { ["path"] = path }));
        return (read.Split('\n')[1]["Revision: ".Length..], read[(read.IndexOf("\n\n", StringComparison.Ordinal) + 2)..]);
    }

    private Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        _client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
