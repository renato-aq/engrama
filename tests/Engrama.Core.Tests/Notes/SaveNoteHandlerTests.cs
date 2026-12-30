using Engrama.Core.Notes;
using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class SaveNoteHandlerTests
{
    private readonly InMemoryNoteRepository _notes = new();
    private readonly SaveNoteHandler _handler;

    public SaveNoteHandlerTests()
    {
        _handler = new SaveNoteHandler(_notes, new FixedTimeProvider(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero)), new KeywordRelatedNotes());
    }

    [Fact]
    public async Task Saves_general_knowledge_in_the_folder_of_its_type()
    {
        var saved = ResultAssert.Success(await SaveAsync(new("Restoring a PostgreSQL backup", "runbook", "## Steps\n", ["PostgreSQL"], null)));

        Assert.Equal("runbooks/restoring-a-postgresql-backup.md", saved.Path.Value);
        Assert.Equal(
            "---\ntitle: Restoring a PostgreSQL backup\ntype: runbook\ntags: [postgresql]\ncreated: 2026-12-08\n---\n\n## Steps\n",
            _notes.Notes[saved.Path.Value].Content);
        Assert.Equal(_notes.Notes[saved.Path.Value].Revision, saved.Revision);
    }

    [Fact]
    public async Task A_project_note_creates_the_project_named_after_its_title()
    {
        var saved = ResultAssert.Success(await SaveAsync(new("Payments Gateway", "project", "## Overview\n", null, null)));

        Assert.Equal("projects/payments-gateway/overview.md", saved.Path.Value);
        Assert.Contains("project: payments-gateway\n", _notes.Notes[saved.Path.Value].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_project_notes_in_the_folder_of_the_project()
    {
        _notes.Add("projects/payments-gateway/overview.md", "x");

        var saved = ResultAssert.Success(await SaveAsync(new("Deploy", "runbook", "Steps", null, "payments-gateway")));

        Assert.Equal("projects/payments-gateway/runbooks/deploy.md", saved.Path.Value);
    }

    [Fact]
    public async Task Saves_references_in_their_folder_with_and_without_a_project()
    {
        _notes.Add("projects/dirf/overview.md", "x");

        var general = ResultAssert.Success(await SaveAsync(new("OAuth 2.0 authorization code flow", "reference", "## Summary\n", null, null)));
        var inProject = ResultAssert.Success(await SaveAsync(new("DirfApp front-end architecture", "reference", "## Summary\n", null, "dirf")));

        Assert.Equal("references/oauth-2-0-authorization-code-flow.md", general.Path.Value);
        Assert.Equal("projects/dirf/references/dirfapp-front-end-architecture.md", inProject.Path.Value);
        Assert.Equal(
            "---\ntitle: DirfApp front-end architecture\ntype: reference\nproject: dirf\ncreated: 2026-12-08\n---\n\n## Summary\n",
            _notes.Notes[inProject.Path.Value].Content);
    }

    [Fact]
    public async Task Refuses_an_unknown_project_and_lists_the_existing_ones()
    {
        _notes.Add("projects/payments-gateway/overview.md", "x");
        _notes.Add("projects/engrama/overview.md", "x");

        var result = await SaveAsync(new("Deploy", "runbook", "Steps", null, "payment-gateway"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("`engrama`, `payments-gateway`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("type `project`", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, _notes.Notes.Count);
    }

    [Fact]
    public async Task A_plan_note_creates_a_folder_named_after_its_title()
    {
        _notes.Add("projects/dirf/overview.md", "x");

        var general = ResultAssert.Success(await SaveAsync(new("Learn RAG", "plan", "## Goal\n", null, null)));
        var inProject = ResultAssert.Success(await SaveAsync(new("Migração para EF Core", "plan", "## Goal\n", null, "dirf")));

        Assert.Equal("plans/learn-rag/plan.md", general.Path.Value);
        Assert.Equal("projects/dirf/plans/migracao-para-ef-core/plan.md", inProject.Path.Value);
        Assert.DoesNotContain("plan:", _notes.Notes[inProject.Path.Value].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_a_spec_in_the_folder_of_its_plan()
    {
        _notes.Add("projects/dirf/overview.md", "x");
        _notes.Add("projects/dirf/plans/migracao-para-ef-core/plan.md", "x");

        var saved = ResultAssert.Success(await SaveAsync(new("001 Criar o DbContext", "spec", "## Goal\n", null, "dirf", "migracao-para-ef-core")));

        Assert.Equal("projects/dirf/plans/migracao-para-ef-core/specs/001-criar-o-dbcontext.md", saved.Path.Value);
        Assert.Equal(
            "---\ntitle: \"001 Criar o DbContext\"\ntype: spec\nproject: dirf\nplan: migracao-para-ef-core\ncreated: 2026-12-08\n---\n\n## Goal\n",
            _notes.Notes[saved.Path.Value].Content);
    }

    [Fact]
    public async Task Refuses_a_spec_whose_plan_does_not_exist_in_the_project_and_lists_its_plans()
    {
        _notes.Add("projects/dirf/overview.md", "x");
        _notes.Add("projects/dirf/plans/migracao-para-ef-core/plan.md", "x");
        _notes.Add("projects/dirf/plans/upgrade-angular/plan.md", "x");
        _notes.Add("projects/dirf/plans/no-plan-note/specs/001-a.md", "x");
        _notes.Add("projects/other/plans/elsewhere/plan.md", "x");
        _notes.Add("plans/learn-rag/plan.md", "x");

        var result = await SaveAsync(new("001 Criar o DbContext", "spec", "x", null, "dirf", "learn-rag"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("The plan `learn-rag` does not exist in the project `dirf`.", failure.Message, StringComparison.Ordinal);
        Assert.Contains("The existing plans of the project `dirf` are: `migracao-para-ef-core`, `upgrade-angular`.", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Use one of them, or create the plan first by saving a note of type `plan` with the project `dirf`.", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`projects/dirf/plans/<plan>/plan.md`", failure.Message, StringComparison.Ordinal);
        Assert.Equal(6, _notes.Notes.Count);
    }

    [Fact]
    public async Task Refuses_a_spec_whose_plan_does_not_exist_without_a_project()
    {
        _notes.Add("projects/dirf/plans/migracao-para-ef-core/plan.md", "x");

        var result = await SaveAsync(new("001 Chunking", "spec", "x", null, null, "migracao-para-ef-core"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains(
            "does not exist without a project. There are no plans without a project yet. To add specs, create the "
            + "plan first by saving a note of type `plan` without `project`.",
            failure.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Use one of them", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("same `project`", failure.Message, StringComparison.Ordinal);
        Assert.Single(_notes.Notes);
    }

    [Fact]
    public async Task Lists_the_plans_without_a_project_when_the_plan_of_a_general_spec_is_missing()
    {
        _notes.Add("plans/learn-rag/plan.md", "x");
        _notes.Add("plans/learn-go/plan.md", "x");
        _notes.Add("projects/dirf/plans/migracao-para-ef-core/plan.md", "x");

        var result = await SaveAsync(new("001 Chunking", "spec", "x", null, null, "migracao-para-ef-core"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("The existing plans without a project are: `learn-go`, `learn-rag`. Use one of them, or create the plan first by saving a note of type `plan` without `project`.", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`plans/<plan>/plan.md`", failure.Message, StringComparison.Ordinal);
        Assert.Equal(3, _notes.Notes.Count);
    }

    [Fact]
    public async Task Refuses_a_plan_in_a_project_that_does_not_exist()
    {
        _notes.Add("projects/dirf/overview.md", "x");

        var result = await SaveAsync(new("Migrate", "plan", "x", null, "nope"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("The project `nope` does not exist. The existing projects are: `dirf`.", failure.Message, StringComparison.Ordinal);
        Assert.Single(_notes.Notes);
    }

    [Fact]
    public async Task Checks_the_project_of_a_spec_before_its_plan()
    {
        var result = await SaveAsync(new("001 A", "spec", "x", null, "nope", "migrate"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Contains("The project `nope` does not exist", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("plans/learn-rag/plan.md", "Learn RAG", "plan", null)]
    [InlineData("plans/learn-rag/specs/001-chunking.md", "001 Chunking", "spec", "learn-rag")]
    public async Task A_taken_plan_or_spec_title_explains_how_to_merge(string path, string title, string type, string? plan)
    {
        _notes.Add("plans/learn-rag/plan.md", "old");
        _notes.Add("plans/learn-rag/specs/001-chunking.md", "old");

        var result = await SaveAsync(new(title, type, "new", null, null, plan));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains($"`{path}`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`update_note`", failure.Message, StringComparison.Ordinal);
        Assert.Equal("old", _notes.Notes[path].Content);
    }

    [Fact]
    public async Task Refuses_a_plan_for_a_note_that_is_not_a_spec()
    {
        var message = ResultAssert.Invalid(await SaveAsync(new("Deploy", "runbook", "x", null, null, "migrate")));

        Assert.Contains("`plan` is only for notes of type `spec`", message, StringComparison.Ordinal);
        Assert.Empty(_notes.Notes);
    }

    [Fact]
    public async Task A_taken_title_saves_nothing_and_explains_how_to_merge()
    {
        _notes.Add("runbooks/deploy.md", "old");

        var result = await SaveAsync(new("Deploy", "runbook", "new", null, null));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains("`runbooks/deploy.md`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`read_note`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`update_note`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("more specific title", failure.Message, StringComparison.Ordinal);
        Assert.Equal("old", _notes.Notes["runbooks/deploy.md"].Content);
    }

    [Fact]
    public async Task Reports_every_problem_at_once()
    {
        var message = ResultAssert.Invalid(await SaveAsync(new("日本語", "recipe", " ", null, null)));

        Assert.Contains("Latin letters", message, StringComparison.Ordinal);
        Assert.Contains("`type`", message, StringComparison.Ordinal);
        Assert.Contains("`body` is required", message, StringComparison.Ordinal);
        Assert.Empty(_notes.Notes);
    }

    [Fact]
    public async Task Refuses_a_project_note_with_another_project()
    {
        var message = ResultAssert.Invalid(await SaveAsync(new("Payments Gateway", "project", "x", null, "payments")));

        Assert.Contains("creates the project `payments-gateway`", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Limits_the_length_of_the_body()
    {
        ResultAssert.Invalid(await SaveAsync(new("Big", "note", new string('a', SaveNoteHandler.MaxBodyLength + 1), null, null)));
    }

    [Fact]
    public async Task Saves_a_note_in_the_folder_of_a_grouped_project_without_naming_the_group()
    {
        _notes.Add("projects/acme/billing/overview.md", "x");

        var saved = ResultAssert.Success(await SaveAsync(new("Invoice rules", "reference", "## Summary\n", null, "billing")));

        Assert.Equal("projects/acme/billing/references/invoice-rules.md", saved.Path.Value);
        Assert.Equal(
            "---\ntitle: Invoice rules\ntype: reference\nproject: billing\ncreated: 2026-12-08\n---\n\n## Summary\n",
            _notes.Notes[saved.Path.Value].Content);
    }

    [Fact]
    public async Task Saves_a_plan_and_its_spec_in_the_folder_of_a_grouped_project()
    {
        _notes.Add("projects/acme/billing/overview.md", "x");

        var plan = ResultAssert.Success(await SaveAsync(new("Migrate to EF Core", "plan", "## Goal\n", null, "billing")));
        var spec = ResultAssert.Success(await SaveAsync(new("001 Create the DbContext", "spec", "## Goal\n", null, "billing", "migrate-to-ef-core")));

        Assert.Equal("projects/acme/billing/plans/migrate-to-ef-core/plan.md", plan.Path.Value);
        Assert.Equal("projects/acme/billing/plans/migrate-to-ef-core/specs/001-create-the-dbcontext.md", spec.Path.Value);
    }

    [Fact]
    public async Task Refuses_a_spec_whose_plan_is_not_in_the_grouped_project_and_cites_its_folder()
    {
        _notes.Add("projects/acme/billing/overview.md", "x");
        _notes.Add("projects/acme/billing/plans/migrate-to-ef-core/plan.md", "x");
        _notes.Add("projects/acme/website/overview.md", "x");
        _notes.Add("projects/acme/website/plans/redesign/plan.md", "x");

        var result = await SaveAsync(new("001 Colors", "spec", "x", null, "billing", "redesign"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("The existing plans of the project `billing` are: `migrate-to-ef-core`.", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`projects/acme/billing/plans/<plan>/plan.md`", failure.Message, StringComparison.Ordinal);
        Assert.Equal(4, _notes.Notes.Count);
    }

    [Fact]
    public async Task A_group_is_not_a_project_and_is_not_listed_as_one()
    {
        _notes.Add("projects/acme/billing/overview.md", "x");
        _notes.Add("projects/engrama/overview.md", "x");

        var result = await SaveAsync(new("Deploy", "runbook", "x", null, "acme"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains(
            "The project `acme` does not exist. The existing projects are: `billing`, `engrama`.", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, _notes.Notes.Count);
    }

    [Fact]
    public async Task Lists_a_project_in_two_folders_only_once()
    {
        _notes.Add("projects/acme/billing/overview.md", "x");
        _notes.Add("projects/billing/overview.md", "x");

        var result = await SaveAsync(new("Deploy", "runbook", "x", null, "nope"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Contains("The existing projects are: `billing`.", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Invoice rules", "reference", "billing", null)]
    [InlineData("001 Create the DbContext", "spec", "billing", "migrate")]
    [InlineData("Billing", "project", null, null)]
    public async Task Refuses_to_save_in_a_project_that_is_in_two_folders(string title, string type, string? project, string? plan)
    {
        _notes.Add("projects/acme/billing/overview.md", "x");
        _notes.Add("projects/billing/notes/ideas.md", "x");

        var result = await SaveAsync(new(title, type, "x", null, project, plan));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains("`projects/acme/billing`, `projects/billing`", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, _notes.Notes.Count);
    }

    [Fact]
    public async Task Refuses_to_create_a_project_that_already_exists_in_a_group()
    {
        _notes.Add("projects/acme/billing/overview.md", "old");

        var result = await SaveAsync(new("Billing", "project", "new", null, null));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains("`projects/acme/billing/overview.md`", failure.Message, StringComparison.Ordinal);
        Assert.Equal("old", Assert.Single(_notes.Notes).Value.Content);
    }

    [Fact]
    public async Task A_project_folder_without_an_overview_can_receive_it()
    {
        _notes.Add("projects/legacy-app/notes/ideas.md", "x");

        var saved = ResultAssert.Success(await SaveAsync(new("Legacy app", "project", "## Overview\n", null, null)));

        Assert.Equal("projects/legacy-app/overview.md", saved.Path.Value);
    }

    private Task<Engrama.Core.Result<SavedNote>> SaveAsync(SaveNoteCommand command) =>
        _handler.HandleAsync(command, TestContext.Current.CancellationToken);
}
