using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class StoredNoteTests
{
    [Fact]
    public void The_revision_depends_only_on_the_content()
    {
        Assert.Equal(StoredNote.RevisionOf("a"), StoredNote.RevisionOf("a"));
        Assert.NotEqual(StoredNote.RevisionOf("a"), StoredNote.RevisionOf("a\n"));
        Assert.Matches("^[0-9a-f]{16}$", StoredNote.RevisionOf("a"));
    }
}
