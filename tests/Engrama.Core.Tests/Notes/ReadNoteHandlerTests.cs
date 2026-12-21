using Engrama.Core.Notes;
using Engrama.Core.Notes.Links;
using Engrama.Core.Notes.ReadNote;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class ReadNoteHandlerTests
{
    private readonly InMemoryNoteRepository _notes = new();

    [Fact]
    public async Task Returns_the_complete_text_and_its_revision()
    {
        _notes.Add("runbooks/deploy.md", "---\ntitle: Deploy\n---\n\nSteps\n");

        var note = ResultAssert.Success(await ReadAsync("runbooks/deploy.md")).Note;

        Assert.Equal("---\ntitle: Deploy\n---\n\nSteps\n", note.Content);
        Assert.Equal(_notes.Notes["runbooks/deploy.md"].Revision, note.Revision);
    }

    [Fact]
    public async Task A_missing_note_points_to_the_tools_that_find_paths()
    {
        var result = await ReadAsync("runbooks/deploy.md");

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("`list_notes`", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_an_invalid_path()
    {
        Assert.Contains("`..`", ResultAssert.Invalid(await ReadAsync("../secret.md")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lists_the_notes_that_link_to_the_note_in_path_order_each_once()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("plans/migrate/plan.md", Note("Migrate", "See [[runbooks/deploy|Deploy]]."));
        _notes.Add("notes/card-refunds.md", Note("Card refunds", "Twice: [[runbooks/deploy|Deploy]] and [[runbooks/deploy|the deploy]]."));
        _notes.Add("notes/other.md", Note("Other", "[[notes/card-refunds|Card refunds]]"));

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Equal([Backlink("notes/card-refunds.md", "Card refunds"), Backlink("plans/migrate/plan.md", "Migrate")], read.Backlinks);
        Assert.Equal(2, read.TotalBacklinks);
        Assert.Equal(_notes.Notes["runbooks/deploy.md"], read.Note);
    }

    [Fact]
    public async Task A_note_nobody_links_has_no_backlinks()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("notes/a.md", Note("A", "No links."));

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Empty(read.Backlinks);
        Assert.Equal(0, read.TotalBacklinks);
    }

    [Fact]
    public async Task Counts_links_by_path_with_a_heading_an_embed_or_in_a_table()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("notes/heading.md", Note("Heading", "[[runbooks/deploy#Rollback|Rollback]]"));
        _notes.Add("notes/embed.md", Note("Embed", "![[runbooks/deploy|Deploy]]"));
        _notes.Add("notes/table.md", Note("Table", "| a |\n|---|\n| [[runbooks/deploy\\|Deploy]] |"));
        _notes.Add("notes/written-path.md", Note("Written path", "[[runbooks/deploy.md]]"));

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Equal(
            ["notes/embed.md", "notes/heading.md", "notes/table.md", "notes/written-path.md"],
            read.Backlinks.Select(backlink => backlink.Path.Value));
    }

    [Fact]
    public async Task Does_not_count_the_note_itself_code_titles_or_what_is_not_a_link()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Back to [[runbooks/deploy#Top|Deploy]]."));
        _notes.Add("notes/fence.md", Note("Fence", "```\n[[runbooks/deploy|Deploy]]\n```"));
        _notes.Add("notes/span.md", Note("Span", "`[[runbooks/deploy|Deploy]]`"));
        _notes.Add("notes/title.md", Note("Title", "[[Deploy]]"));
        _notes.Add("notes/escaped.md", Note("Escaped", "\\[[runbooks/deploy|Deploy]]"));
        _notes.Add("notes/case.md", Note("Case", "[[Runbooks/Deploy|Deploy]]"));
        _notes.Add("notes/same-note.md", Note("Same note", "[[#runbooks/deploy]]"));

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Empty(read.Backlinks);
    }

    [Fact]
    public async Task An_attachment_embed_with_the_same_name_does_not_count()
    {
        _notes.Add("runbooks/deploy.pdf.md", Note("Deploy PDF", "Steps"));
        _notes.Add("notes/attachment.md", Note("Attachment", "![[runbooks/deploy.pdf]]"));
        _notes.Add("notes/link.md", Note("Link", "[[runbooks/deploy.pdf.md]]"));

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.pdf.md"));

        Assert.Equal(["notes/link.md"], read.Backlinks.Select(backlink => backlink.Path.Value));
    }

    [Fact]
    public async Task A_note_without_front_matter_is_listed_with_its_file_name()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("inbox/idea.md", "Hand-written, see [[runbooks/deploy|Deploy]].");

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Equal([Backlink("inbox/idea.md", "idea")], read.Backlinks);
    }

    [Fact]
    public async Task Lists_at_most_fifty_and_counts_them_all()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        for (var index = 0; index < 73; index++)
        {
            _notes.Add($"notes/n{index:D3}.md", Note($"N{index}", "[[runbooks/deploy|Deploy]]"));
        }

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Equal(ReadNoteHandler.MaxBacklinks, read.Backlinks.Count);
        Assert.Equal(73, read.TotalBacklinks);
        Assert.Equal("notes/n000.md", read.Backlinks[0].Path.Value);
        Assert.Equal("notes/n049.md", read.Backlinks[^1].Path.Value);
    }

    [Fact]
    public async Task Reads_the_repository_once()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("notes/a.md", Note("A", "[[runbooks/deploy|Deploy]]"));
        _notes.Add("notes/b.md", Note("B", "x"));

        ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Equal(1, _notes.Lists);
        Assert.Equal(3, _notes.Reads);
    }

    // Review finding 1: one unreadable note elsewhere does not stop read_note.
    [Theory]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(IOException))]
    public async Task Another_note_that_cannot_be_read_only_costs_the_backlinks(Type exceptionType)
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("notes/a.md", Note("A", "[[runbooks/deploy|Deploy]]"));
        _notes.Unreadable["notes/a.md"] = (Exception)Activator.CreateInstance(exceptionType, "Permission denied.")!;

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.False(read.BacklinksListed);
        Assert.Empty(read.Backlinks);
        Assert.Equal(_notes.Notes["runbooks/deploy.md"].Content, read.Note.Content);
        Assert.Equal(_notes.Notes["runbooks/deploy.md"].Revision, read.Note.Revision);
    }

    [Fact]
    public async Task The_note_that_cannot_be_read_still_fails()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Unreadable["runbooks/deploy.md"] = new UnauthorizedAccessException("Permission denied.");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ReadAsync("runbooks/deploy.md"));
    }

    [Fact]
    public async Task Other_failures_of_the_scan_are_not_hidden()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("notes/a.md", Note("A", "x"));
        _notes.Unreadable["notes/a.md"] = new InvalidOperationException("A bug.");

        await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync("runbooks/deploy.md"));
    }

    // Review finding 2: a path in another case answers for the real path.
    [Fact]
    public async Task A_path_in_another_case_answers_for_the_real_path_with_its_backlinks()
    {
        var notes = new InMemoryNoteRepository { ReadsIgnoreCase = true };
        notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        notes.Add("notes/a.md", Note("A", "[[runbooks/deploy|Deploy]]"));
        notes.Add("notes/b.md", Note("B", "[[Runbooks/Deploy|Deploy]]"));

        var read = ResultAssert.Success(await new ReadNoteHandler(notes).HandleAsync("Runbooks/Deploy.md", TestContext.Current.CancellationToken));

        Assert.Equal("runbooks/deploy.md", read.Note.Path.Value);
        Assert.Equal(notes.Notes["runbooks/deploy.md"].Revision, read.Note.Revision);
        Assert.Equal(["notes/a.md"], read.Backlinks.Select(backlink => backlink.Path.Value));
    }

    [Fact]
    public async Task A_path_in_another_case_is_not_found_where_reads_respect_case()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));

        var result = await ReadAsync("Runbooks/Deploy.md");

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
    }

    // Review finding 3: a link inside invalid front matter is not in the body.
    [Fact]
    public async Task A_link_in_invalid_front_matter_does_not_count_but_one_in_its_body_does()
    {
        _notes.Add("runbooks/deploy.md", Note("Deploy", "Steps"));
        _notes.Add("notes/bad-front-matter.md", "---\ntitle: Bad\nrelated: \"[[runbooks/deploy|Deploy]]\"\n---\n\nNo link.\n");
        _notes.Add("notes/bad-with-body-link.md", "---\ntitle: Bad\n---\n\nSee [[runbooks/deploy|Deploy]].\n");

        var read = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

        Assert.Equal([Backlink("notes/bad-with-body-link.md", "bad-with-body-link")], read.Backlinks);
    }

    private static Backlink Backlink(string path, string title) => new(ResultAssert.Success(NotePath.Parse(path)), title);

    private static string Note(string title, string body) =>
        $"---\ntitle: {title}\ntype: note\ncreated: 2026-12-21\n---\n\n{body}\n";

    private Task<Result<ReadNoteResult>> ReadAsync(string path) =>
        new ReadNoteHandler(_notes).HandleAsync(path, TestContext.Current.CancellationToken);
}
