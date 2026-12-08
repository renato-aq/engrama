using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class NoteLayoutTests
{
    [Theory]
    [InlineData("adr", null, "adrs/the-title.md")]
    [InlineData("runbook", null, "runbooks/the-title.md")]
    [InlineData("incident", null, "incidents/the-title.md")]
    [InlineData("snippet", null, "snippets/the-title.md")]
    [InlineData("meeting", null, "meetings/the-title.md")]
    [InlineData("study", null, "studies/the-title.md")]
    [InlineData("note", null, "notes/the-title.md")]
    [InlineData("runbook", "payments", "projects/payments/runbooks/the-title.md")]
    [InlineData("project", "the-title", "projects/the-title/overview.md")]
    public void Places_notes_by_type_and_project(string type, string? project, string expected)
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create("The Title", type, null, project, new(2026, 12, 8)));

        Assert.Equal(expected, NoteLayout.PathFor(metadata).Value);
    }

    [Theory]
    [InlineData("projects/payments/overview.md", "payments")]
    [InlineData("projects/payments/runbooks/deploy.md", "payments")]
    [InlineData("projects/readme.md", null)]
    [InlineData("runbooks/deploy.md", null)]
    public void Finds_the_project_of_a_path(string path, string? expected)
    {
        Assert.Equal(expected, NoteLayout.ProjectOf(ResultAssert.Success(NotePath.Parse(path))));
    }
}
