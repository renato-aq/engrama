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
    [InlineData("reference", null, "references/the-title.md")]
    [InlineData("reference", "payments", "projects/payments/references/the-title.md")]
    [InlineData("note", null, "notes/the-title.md")]
    [InlineData("runbook", "payments", "projects/payments/runbooks/the-title.md")]
    [InlineData("project", "the-title", "projects/the-title/overview.md")]
    [InlineData("plan", null, "plans/the-title/plan.md")]
    [InlineData("plan", "payments", "projects/payments/plans/the-title/plan.md")]
    public void Places_notes_by_type_and_project(string type, string? project, string expected)
    {
        var folder = project is null ? null : new ProjectFolder(project, Group: null);
        var metadata = ResultAssert.Success(NoteMetadata.Create("The Title", type, null, project, null, new(2026, 12, 8)));

        Assert.Equal(expected, NoteLayout.PathFor(metadata, folder).Value);
    }

    [Theory]
    [InlineData(null, "plans/migrate/specs/the-title.md")]
    [InlineData("payments", "projects/payments/plans/migrate/specs/the-title.md")]
    public void Places_specs_in_the_folder_of_their_plan(string? project, string expected)
    {
        var folder = project is null ? null : new ProjectFolder(project, Group: null);
        var metadata = ResultAssert.Success(NoteMetadata.Create("The Title", "spec", null, project, "migrate", new(2026, 12, 8)));

        Assert.Equal(expected, NoteLayout.PathFor(metadata, folder).Value);
    }

    [Fact]
    public void Finds_the_plans_of_a_scope_by_their_plan_note()
    {
        string[] paths =
        [
            "plans/learn-rag/plan.md",
            "plans/learn-rag/specs/plan.md",
            "plans/no-plan-note/specs/001-a.md",
            "plans/plan.md",
            "projects/payments/plans/migrate/plan.md",
            "projects/payments/plans/migrate/specs/001-a.md",
            "projects/billing/plans/other/plan.md",
        ];
        var notePaths = paths.Select(path => ResultAssert.Success(NotePath.Parse(path))).ToList();

        Assert.Equal(["learn-rag"], NoteLayout.PlansIn(notePaths, null).ToList());
        Assert.Equal(["migrate"], NoteLayout.PlansIn(notePaths, new ProjectFolder("payments", Group: null)).ToList());
        Assert.Empty(NoteLayout.PlansIn(notePaths, new ProjectFolder("engrama", Group: null)).ToList());
    }

    [Theory]
    [InlineData("projects/payments/plans/migrate/plan.md", "plan", null, "migrate")]
    [InlineData("plans/migrate/plan.md", "plan", null, "migrate")]
    [InlineData("notes/migrate.md", "plan", null, null)]
    [InlineData("plans/migrate/other.md", "plan", null, null)]
    [InlineData("archive/plans/migrate/plan.md", "plan", null, null)]
    [InlineData("foo/bar/plans/migrate/plan.md", "plan", null, null)]
    [InlineData("projects/payments/plans/migrate/specs/plan.md", "plan", null, null)]
    [InlineData("projects/payments/plans/a/specs/plans/migrate/plan.md", "plan", null, null)]
    [InlineData("anywhere/001-a.md", "spec", "migrate", "migrate")]
    [InlineData("plans/migrate/notes.md", "note", null, null)]
    public void Finds_the_plan_of_a_note(string path, string type, string? plan, string? expected)
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create("Title", type, null, null, plan, new(2026, 12, 8)));

        Assert.Equal(expected, NoteLayout.PlanOf(ResultAssert.Success(NotePath.Parse(path)), metadata));
    }

    [Theory]
    [InlineData("projects/payments/overview.md", "payments")]
    [InlineData("projects/payments/runbooks/deploy.md", "payments")]
    [InlineData("projects/payments/plans/migrate/specs/001-a.md", "payments")]
    [InlineData("projects/readme.md", null)]
    [InlineData("runbooks/deploy.md", null)]
    public void Finds_the_project_of_a_path(string path, string? expected)
    {
        Assert.Equal(expected, NoteLayout.ProjectOf(ResultAssert.Success(NotePath.Parse(path))));
    }
}
