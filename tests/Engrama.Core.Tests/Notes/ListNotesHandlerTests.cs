using Engrama.Core.Notes.ListNotes;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class ListNotesHandlerTests
{
    private readonly InMemoryNoteRepository _notes = new();

    public ListNotesHandlerTests()
    {
        _notes.Add("runbooks/backup.md", Note("Backup", "runbook", "[PostgreSQL, ops]", null));
        _notes.Add("projects/payments/overview.md", Note("Payments", "project", "[]", "payments"));
        _notes.Add("projects/payments/runbooks/deploy.md", Note("Deploy", "runbook", "[kubernetes]", "payments"));
        _notes.Add("studies/rag.md", Note("RAG", "study", "[ops]", null));
        _notes.Add("inbox/idea.md", "Just an idea");
    }

    [Fact]
    public async Task The_plan_filter_returns_the_plan_and_its_specs()
    {
        _notes.Add("projects/payments/plans/migrate/plan.md", Note("Migrate", "plan", "[]", "payments"));
        _notes.Add("projects/payments/plans/migrate/specs/001-a.md", Spec("001 A", "payments", "migrate"));
        _notes.Add("projects/payments/plans/migrate/specs/002-b.md", Spec("002 B", "payments", "migrate"));
        _notes.Add("projects/payments/plans/other/plan.md", Note("Other", "plan", "[]", "payments"));
        _notes.Add("plans/migrate/plan.md", Note("Migrate", "plan", "[]", null));
        _notes.Add("plans/migrate/specs/001-c.md", Spec("001 C", null, "migrate"));
        _notes.Add("plans/migrate/specs/draft.md", "No front matter");

        var inProject = ResultAssert.Success(await ListAsync(new(null, null, null, "payments", null, "migrate")));
        var everywhere = ResultAssert.Success(await ListAsync(new(null, null, null, null, null, " migrate ")));
        var specs = ResultAssert.Success(await ListAsync(new(null, "spec", null, "payments", null, "migrate")));

        Assert.Equal(
            ["projects/payments/plans/migrate/plan.md", "projects/payments/plans/migrate/specs/001-a.md", "projects/payments/plans/migrate/specs/002-b.md"],
            inProject.Notes.Select(note => note.Path.Value));
        Assert.Equal(5, everywhere.Total);
        Assert.Equal(2, specs.Total);
    }

    // ADR-012, rule 16.
    [Fact]
    public async Task The_plan_filter_returns_the_plan_and_its_specs_of_a_project_in_a_group()
    {
        _notes.Add("projects/acme/billing/overview.md", Note("Billing", "project", "[]", "billing"));
        _notes.Add("projects/acme/billing/plans/migrate/plan.md", Note("Migrate", "plan", "[]", "billing"));
        _notes.Add("projects/acme/billing/plans/migrate/specs/001-a.md", Spec("001 A", "billing", "migrate"));
        _notes.Add("projects/acme/billing/plans/other/plan.md", Note("Other", "plan", "[]", "billing"));

        var list = ResultAssert.Success(await ListAsync(new(null, null, null, null, null, "migrate")));

        Assert.Equal(
            ["projects/acme/billing/plans/migrate/plan.md", "projects/acme/billing/plans/migrate/specs/001-a.md"],
            list.Notes.Select(note => note.Path.Value));
    }

    // ADR-012, rule 18.
    [Fact]
    public async Task The_folder_of_a_group_returns_the_notes_of_all_its_projects()
    {
        _notes.Add("projects/acme/billing/overview.md", Note("Billing", "project", "[]", "billing"));
        _notes.Add("projects/acme/billing/runbooks/close-month.md", Note("Close the month", "runbook", "[]", "billing"));
        _notes.Add("projects/acme/website/overview.md", Note("Website", "project", "[]", "website"));
        _notes.Add("projects/acme-tools/overview.md", Note("Acme tools", "project", "[]", "acme-tools"));

        var list = ResultAssert.Success(await ListAsync(new("projects/acme", null, null, null, null)));

        Assert.Equal(
            ["projects/acme/billing/overview.md", "projects/acme/billing/runbooks/close-month.md", "projects/acme/website/overview.md"],
            list.Notes.Select(note => note.Path.Value));
    }

    [Fact]
    public async Task Lists_every_note_in_path_order()
    {
        var list = ResultAssert.Success(await ListAsync(new(null, null, null, null, null)));

        Assert.Equal(5, list.Total);
        Assert.Equal(
            ["inbox/idea.md", "projects/payments/overview.md", "projects/payments/runbooks/deploy.md", "runbooks/backup.md", "studies/rag.md"],
            list.Notes.Select(note => note.Path.Value));
        Assert.Null(list.Notes[0].Note);
        Assert.Equal("idea", list.Notes[0].Title);
    }

    [Theory]
    [InlineData("projects/payments", null, null, null, new[] { "projects/payments/overview.md", "projects/payments/runbooks/deploy.md" })]
    [InlineData("/runbooks/", null, null, null, new[] { "runbooks/backup.md" })]
    [InlineData(null, "runbook", null, null, new[] { "projects/payments/runbooks/deploy.md", "runbooks/backup.md" })]
    [InlineData(null, null, "#OPS", null, new[] { "runbooks/backup.md", "studies/rag.md" })]
    [InlineData(null, null, null, "payments", new[] { "projects/payments/overview.md", "projects/payments/runbooks/deploy.md" })]
    [InlineData(null, "runbook", null, "payments", new[] { "projects/payments/runbooks/deploy.md" })]
    [InlineData("run", null, null, null, new string[0])]
    public async Task Combines_filters(string? folder, string? type, string? tag, string? project, string[] expected)
    {
        var list = ResultAssert.Success(await ListAsync(new(folder, type, tag, project, null)));

        Assert.Equal(expected, list.Notes.Select(note => note.Path.Value));
    }

    [Theory]
    [InlineData(null, new[] { "projects/payments/references/ledger.md", "references/oauth.md" })]
    [InlineData("payments", new[] { "projects/payments/references/ledger.md" })]
    public async Task Filters_references_by_type_and_project(string? project, string[] expected)
    {
        _notes.Add("references/oauth.md", Note("OAuth", "reference", "[]", null));
        _notes.Add("projects/payments/references/ledger.md", Note("Ledger", "reference", "[]", "payments"));

        var list = ResultAssert.Success(await ListAsync(new(null, "reference", null, project, null)));

        Assert.Equal(expected, list.Notes.Select(note => note.Path.Value));
    }

    // The wiki page of a project is in the old layout: new ones are refused, but the existing ones stay valid
    // (ADR-013, rules 4 and 8). It is outside the folder of the project, so only this filter lists it with the project.
    [Fact]
    public async Task The_project_filter_returns_the_wiki_page_of_the_project_in_the_old_layout()
    {
        _notes.Add("projects/acme/billing/overview.md", Note("Billing", "project", "[]", "billing"));
        _notes.Add("wiki/projects/billing.md", Note("Billing wiki", "wiki", "[]", "billing"));
        _notes.Add("wiki/projects/payments.md", Note("Payments wiki", "wiki", "[]", "payments"));
        _notes.Add("wiki/jwt.md", Note("JWT", "wiki", "[]", null));

        var list = ResultAssert.Success(await ListAsync(new(null, null, null, "billing", null)));

        Assert.Equal(
            ["projects/acme/billing/overview.md", "wiki/projects/billing.md"],
            list.Notes.Select(note => note.Path.Value));
    }

    [Fact]
    public async Task Limits_the_notes_returned_but_counts_them_all()
    {
        var list = ResultAssert.Success(await ListAsync(new(null, null, null, null, 2)));

        Assert.Equal(2, list.Notes.Count);
        Assert.Equal(5, list.Total);
    }

    [Fact]
    public async Task Reports_invalid_filters_at_once()
    {
        var message = ResultAssert.Invalid(await ListAsync(new(null, "recipe", null, null, 0)));

        Assert.Contains("`type`", message, StringComparison.Ordinal);
        Assert.Contains("`limit`", message, StringComparison.Ordinal);
    }

    private static string Spec(string title, string? project, string plan) =>
        $"---\ntitle: {title}\ntype: spec\n{(project is null ? "" : $"project: {project}\n")}plan: {plan}\ncreated: 2026-12-08\n---\n\nBody\n";

    private static string Note(string title, string type, string tags, string? project) =>
        $"---\ntitle: {title}\ntype: {type}\ntags: {tags}\n{(project is null ? "" : $"project: {project}\n")}created: 2026-12-08\n---\n\nBody\n";

    private Task<Result<NoteList>> ListAsync(ListNotesQuery query) =>
        new ListNotesHandler(_notes).HandleAsync(query, TestContext.Current.CancellationToken);
}
