using System.Collections.Concurrent;
using Engrama.Core.Notes;
using Engrama.Core.Notes.Related;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

// Spec 005: the related notes part of the results of save_note and update_note.
public sealed class RelatedNotesToolTests : IAsyncLifetime
{
    private const string RelatedHeader =
        "Notes that may be related, best match first. Add [[Title]] links to them with update_note only where the relation is real, not for every suggestion:";

    private readonly EngramaFactory _factory = new();
    private McpClient _client = null!;

    public async ValueTask InitializeAsync() => _client = await _factory.ConnectAsync();

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Saving_lists_the_related_notes_last()
    {
        await SaveAsync("Rotating certificates", "runbook", "Steps.");
        await SaveAsync("mTLS certificates explained", "study", "Text.");
        await SaveAsync("RAG chunking", "study", "Text.");

        var text = await SaveAsync("Rotating mTLS certificates", "note", "Text.");

        Assert.Matches(
            "^Saved the note at `notes/rotating-mtls-certificates.md`. Revision: `[0-9a-f]{16}`.\n\n"
            + System.Text.RegularExpressions.Regex.Escape(RelatedHeader) + "\n"
            + @"- runbooks/rotating-certificates.md \| Rotating certificates\n"
            + @"- studies/mtls-certificates-explained.md \| mTLS certificates explained$",
            text);
    }

    [Fact]
    public async Task Related_notes_come_after_the_link_reports_and_leave_out_the_linked_notes()
    {
        await SaveAsync("Rotating certificates", "runbook", "Steps.");
        await SaveAsync("mTLS certificates explained", "study", "Text.");

        var text = await SaveAsync("Rotating mTLS certificates", "note", "See [[mTLS certificates explained]] and [[Missing guide]].");

        Assert.Matches(
            "^Saved the note at `notes/rotating-mtls-certificates.md`. Revision: `[0-9a-f]{16}`.\n\n"
            + @"Links stored by path, so the saved text differs from what you sent:\n"
            + @"- \[\[mTLS certificates explained]] is stored as \[\[studies/mtls-certificates-explained\|mTLS certificates explained]]\n\n"
            + @"Unresolved links, kept as written. Create the missing note, or correct the title or path, then write this note again:\n"
            + @"- \[\[Missing guide]]\n\n"
            + System.Text.RegularExpressions.Regex.Escape(RelatedHeader) + "\n"
            + @"- runbooks/rotating-certificates.md \| Rotating certificates$",
            text);
    }

    [Fact]
    public async Task Nothing_similar_adds_nothing()
    {
        await SaveAsync("RAG chunking", "study", "Text.");

        Assert.Matches("^Saved the note at `notes/weekly-plan.md`. Revision: `[0-9a-f]{16}`.$", await SaveAsync("Weekly plan", "note", "Text."));
    }

    [Fact]
    public async Task Updating_lists_them_again_only_when_the_title_or_tags_change()
    {
        await SaveAsync("Rotating certificates", "runbook", "Steps.");
        await SaveAsync("Certificates", "note", "Text.");

        var bodyOnly = await UpdateAsync("notes/certificates.md", content => content.Replace("Text.", "More text.", StringComparison.Ordinal));
        var retitled = await UpdateAsync("notes/certificates.md", content => content.Replace("title: Certificates", "title: Rotating certificates guide", StringComparison.Ordinal));

        Assert.Matches("^Updated the note at `notes/certificates.md`. Revision: `[0-9a-f]{16}`.$", bodyOnly);
        Assert.EndsWith($"{RelatedHeader}\n- runbooks/rotating-certificates.md | Rotating certificates", retitled, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_instructions_and_descriptions_mention_related_notes()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("Saving suggests related notes: link only those that are really related", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains("The result also suggests related notes that may be worth linking.", Assert.Single(tools, tool => tool.Name == "save_note").Description, StringComparison.Ordinal);
        Assert.Contains("the result suggests related notes again", Assert.Single(tools, tool => tool.Name == "update_note").Description, StringComparison.Ordinal);
    }

    // Review finding 4: the write succeeds, the result has no related part, and the log keeps the cause.
    [Fact]
    public async Task A_failing_similarity_is_logged_and_left_out_of_the_result()
    {
        var logs = new CollectingLoggerProvider();
        await using var factory = new EngramaFactory();
        await using var failing = factory.WithWebHostBuilder(builder => builder
            .ConfigureTestServices(services => services.AddSingleton<IRelatedNotes, FailingRelatedNotes>())
            .ConfigureLogging(logging => logging.AddProvider(logs)));
        await using var client = await EngramaFactory.ConnectAsync(failing);

        var result = await client.CallToolAsync(
            "save_note",
            new Dictionary<string, object?> { ["title"] = "Rotating mTLS certificates", ["type"] = "note", ["body"] = "Text." },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotEqual(true, result.IsError);
        Assert.Matches("^Saved the note at `notes/rotating-mtls-certificates.md`. Revision: `[0-9a-f]{16}`.$", Text(result));
        var entry = Assert.Single(logs.Entries, entry => entry.Message.Contains("related notes", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("The related notes of notes/rotating-mtls-certificates.md could not be found.", entry.Message);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    private async Task<string> SaveAsync(string title, string type, string body)
    {
        var result = await CallAsync("save_note", new() { ["title"] = title, ["type"] = type, ["body"] = body });
        Assert.NotEqual(true, result.IsError);
        return Text(result);
    }

    private async Task<string> UpdateAsync(string path, Func<string, string> change)
    {
        var read = Text(await CallAsync("read_note", new() { ["path"] = path }));
        var revision = read.Split('\n')[1]["Revision: ".Length..];
        var content = read[(read.IndexOf("\n\n", StringComparison.Ordinal) + 2)..];

        var result = await CallAsync("update_note", new() { ["path"] = path, ["content"] = change(content), ["revision"] = revision });
        Assert.NotEqual(true, result.IsError);
        return Text(result);
    }

    private Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        _client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    private sealed class FailingRelatedNotes : IRelatedNotes
    {
        public Task<IReadOnlyList<RelatedNote>> FindAsync(
            RelatedNotesQuery query, IReadOnlyList<ScannedNote> notes, int limit, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The similarity failed.");
    }

    private sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

    private sealed class CollectingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        public IReadOnlyCollection<LogEntry> Entries => _entries;

        public ILogger CreateLogger(string categoryName) => new Collector(_entries);

        public void Dispose()
        {
        }

        private sealed class Collector(ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Enqueue(new LogEntry(logLevel, formatter(state, exception), exception));
        }
    }
}
