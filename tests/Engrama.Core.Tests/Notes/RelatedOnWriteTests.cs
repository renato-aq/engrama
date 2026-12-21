using Engrama.Core.Notes;
using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Notes.UpdateNote;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

// Spec 005: save_note and update_note suggest related notes after the write.
public class RelatedOnWriteTests
{
    private static readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));

    private readonly InMemoryNoteRepository _notes = new();

    public RelatedOnWriteTests()
    {
        _notes.Add("runbooks/rotating-certificates.md", Note("Rotating certificates", "kubernetes", "Steps."));
        _notes.Add("studies/mtls.md", Note("mTLS certificates explained", "security", "Text."));
        _notes.Add("studies/rag.md", Note("RAG chunking", "ai", "Text."));
    }

    [Fact]
    public async Task Saving_lists_the_related_notes_but_not_those_it_links_to()
    {
        var saved = await SaveAsync("Rotating mTLS certificates", "Background in [[mTLS certificates explained]].");

        Assert.Equal([Related("runbooks/rotating-certificates.md", "Rotating certificates")], saved.Related);
    }

    [Fact]
    public async Task A_note_with_nothing_similar_lists_nothing()
    {
        Assert.Empty((await SaveAsync("Weekly sync 2026-12-21", "Notes.")).Related);
    }

    [Fact]
    public async Task A_failing_similarity_leaves_the_write_successful()
    {
        var save = new SaveNoteHandler(_notes, _time, new FailingRelatedNotes());
        var update = new UpdateNoteHandler(_notes, new FailingRelatedNotes());

        var saved = ResultAssert.Success(await save.HandleAsync(new("Rotating mTLS certificates", "note", "Text.", null, null), TestContext.Current.CancellationToken));
        var content = _notes.Notes[saved.Path.Value].Content.Replace("title: Rotating mTLS certificates", "title: Rotating mTLS certificates again", StringComparison.Ordinal);
        var updated = ResultAssert.Success(await update.HandleAsync(new(saved.Path.Value, content, saved.Revision), TestContext.Current.CancellationToken));

        Assert.Empty(saved.Related);
        Assert.Empty(updated.Related);
        Assert.IsType<InvalidOperationException>(saved.RelatedFailure);
        Assert.IsType<InvalidOperationException>(updated.RelatedFailure);
        Assert.Equal(content, _notes.Notes[saved.Path.Value].Content);
        Assert.Equal(_notes.Notes[saved.Path.Value].Revision, updated.Revision);
    }

    [Fact]
    public async Task A_cancelled_search_for_related_notes_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var save = new SaveNoteHandler(_notes, _time, new CancellingRelatedNotes(cancellation));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => save.HandleAsync(new("Rotating mTLS certificates", "note", "Text.", null, null), cancellation.Token));
    }

    [Fact]
    public async Task Updating_lists_related_notes_only_when_the_title_or_tags_change()
    {
        var saved = await SaveAsync("Certificates", "Text.");
        var original = _notes.Notes[saved.Path.Value].Content;

        var bodyOnly = await UpdateAsync(saved.Path.Value, original.Replace("Text.", "More text.", StringComparison.Ordinal));
        var retitled = await UpdateAsync(saved.Path.Value, _notes.Notes[saved.Path.Value].Content.Replace("title: Certificates", "title: Rotating certificates", StringComparison.Ordinal));
        var retagged = await UpdateAsync(saved.Path.Value, _notes.Notes[saved.Path.Value].Content.Replace("created:", "tags: [mtls]\ncreated:", StringComparison.Ordinal));

        Assert.Empty(bodyOnly.Related);
        Assert.Equal(["runbooks/rotating-certificates.md", "studies/mtls.md"], retitled.Related.Select(note => note.Path.Value));
        Assert.Equal(["runbooks/rotating-certificates.md", "studies/mtls.md"], retagged.Related.Select(note => note.Path.Value));
    }

    [Fact]
    public async Task A_successful_search_carries_no_failure()
    {
        Assert.Null((await SaveAsync("Rotating mTLS certificates", "Text.")).RelatedFailure);
    }

    // Review finding 5: the query is the words of the title and tags, not their spelling.
    [Fact]
    public async Task Reordered_tags_or_a_change_of_case_in_the_title_do_not_repeat_the_list()
    {
        var saved = await SaveAsync("Rotating mTLS certificates", "Text.", ["security", "mtls"]);

        var reordered = await UpdateAsync(saved.Path.Value, _notes.Notes[saved.Path.Value].Content.Replace("tags: [security, mtls]", "tags: [mtls, security]", StringComparison.Ordinal));
        var recased = await UpdateAsync(saved.Path.Value, _notes.Notes[saved.Path.Value].Content.Replace("title: Rotating mTLS certificates", "title: Rotating MTLS Certificates", StringComparison.Ordinal));

        Assert.NotEmpty(saved.Related);
        Assert.Contains("tags: [mtls, security]", _notes.Notes[saved.Path.Value].Content, StringComparison.Ordinal);
        Assert.Empty(reordered.Related);
        Assert.Empty(recased.Related);
    }

    [Fact]
    public async Task Updating_a_note_that_had_no_front_matter_lists_related_notes()
    {
        _notes.Add("inbox/idea.md", "Just text");

        var updated = await UpdateAsync("inbox/idea.md", Note("Rotating mTLS certificates", null, "Just text"));

        Assert.Equal(2, updated.Related.Count);
    }

    [Fact]
    public async Task Saving_and_updating_read_the_repository_once_each()
    {
        var saved = await SaveAsync("Rotating mTLS certificates", "Text.");
        Assert.Equal((1, 3), (_notes.Lists, _notes.Reads));

        await UpdateAsync(saved.Path.Value, _notes.Notes[saved.Path.Value].Content.Replace("title: Rotating mTLS certificates", "title: mTLS rotation", StringComparison.Ordinal));
        Assert.Equal((2, 7), (_notes.Lists, _notes.Reads));
    }

    private async Task<SavedNote> SaveAsync(string title, string body, IReadOnlyList<string>? tags = null) =>
        ResultAssert.Success(await new SaveNoteHandler(_notes, _time, new KeywordRelatedNotes())
            .HandleAsync(new(title, "note", body, tags, null), TestContext.Current.CancellationToken));

    private async Task<SavedNote> UpdateAsync(string path, string content) =>
        ResultAssert.Success(await new UpdateNoteHandler(_notes, new KeywordRelatedNotes())
            .HandleAsync(new(path, content, _notes.Notes[path].Revision), TestContext.Current.CancellationToken));

    private static RelatedNote Related(string path, string title) => new(ResultAssert.Success(NotePath.Parse(path)), title);

    private static string Note(string title, string? tag, string body) =>
        $"---\ntitle: {title}\ntype: note\n{(tag is null ? "" : $"tags: [{tag}]\n")}created: 2026-12-01\n---\n\n{body}\n";

    private sealed class FailingRelatedNotes : IRelatedNotes
    {
        public Task<IReadOnlyList<RelatedNote>> FindAsync(
            RelatedNotesQuery query, IReadOnlyList<ScannedNote> notes, int limit, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The similarity failed.");
    }

    private sealed class CancellingRelatedNotes(CancellationTokenSource cancellation) : IRelatedNotes
    {
        public Task<IReadOnlyList<RelatedNote>> FindAsync(
            RelatedNotesQuery query, IReadOnlyList<ScannedNote> notes, int limit, CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<RelatedNote>>([]);
        }
    }
}
