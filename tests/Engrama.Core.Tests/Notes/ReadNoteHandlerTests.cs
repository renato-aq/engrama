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

        var note = ResultAssert.Success(await ReadAsync("runbooks/deploy.md"));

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

    private Task<Result<Engrama.Core.Notes.StoredNote>> ReadAsync(string path) =>
        new ReadNoteHandler(_notes).HandleAsync(path, TestContext.Current.CancellationToken);
}
