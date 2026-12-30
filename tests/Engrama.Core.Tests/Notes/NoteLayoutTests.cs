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
    [InlineData("project", "the-title", "projects/the-title/overview-the-title.md")]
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

    // ADR-014, rules 1, 5 and 6: two exact names, and no other.
    [Theory]
    [InlineData("overview-billing.md", true)]
    [InlineData("overview.md", true)]
    [InlineData("overview-other.md", false)]
    [InlineData("overview-billing-old.md", false)]
    [InlineData("overview-Billing.md", false)]
    [InlineData("Overview.md", false)]
    [InlineData("billing.md", false)]
    public void Recognizes_the_overview_of_a_folder_by_its_exact_name(string file, bool expected)
    {
        Assert.Equal(expected, NoteLayout.IsOverview("billing", file));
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
    [InlineData("projects/acme/billing/plans/migrate/plan.md", "plan", null, "migrate")]
    [InlineData("projects/payments/notes/plans/migrate/plan.md", "plan", null, null)]
    [InlineData("projects/acme/team/billing/plans/migrate/plan.md", "plan", null, null)]
    [InlineData("anywhere/001-a.md", "spec", "migrate", "migrate")]
    [InlineData("plans/migrate/notes.md", "note", null, null)]
    public void Finds_the_plan_of_a_note(string path, string type, string? plan, string? expected)
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create("Title", type, null, null, plan, new(2026, 12, 8)));

        Assert.Equal(expected, NoteLayout.PlanOf(ResultAssert.Success(NotePath.Parse(path)), metadata));
    }
}
