using Engrama.Core.Notes;
using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Notes.UpdateNote;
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

        Assert.Equal("projects/payments-gateway/overview-payments-gateway.md", saved.Path.Value);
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

    // ADR-014, rules 6 and 8: a similar name is an ordinary note.
    [Theory]
    [InlineData("projects/legacy-app/notes/ideas.md")]
    [InlineData("projects/legacy-app/overview-old.md")]
    public async Task A_project_folder_without_an_overview_can_receive_it(string existing)
    {
        _notes.Add(existing, "x");

        var saved = ResultAssert.Success(await SaveAsync(new("Legacy app", "project", "## Overview\n", null, null)));

        Assert.Equal("projects/legacy-app/overview-legacy-app.md", saved.Path.Value);
    }

    // ADR-012, rules 2 and 11: only the folder says the group.
    [Fact]
    public async Task Creates_a_project_in_a_group_without_writing_the_group()
    {
        var saved = ResultAssert.Success(await SaveAsync(new("Billing", "project", "## Overview\n", null, null, Group: " acme ")));

        Assert.Equal("projects/acme/billing/overview-billing.md", saved.Path.Value);
        Assert.Equal(
            "---\ntitle: Billing\ntype: project\nproject: billing\nkind: software\ncreated: 2026-12-08\n---\n\n## Overview\n",
            Assert.Single(_notes.Notes).Value.Content);
    }

    [Fact]
    public async Task A_blank_group_creates_the_project_without_a_group()
    {
        var saved = ResultAssert.Success(await SaveAsync(new("Billing", "project", "x", null, null, Group: " ")));

        Assert.Equal("projects/billing/overview-billing.md", saved.Path.Value);
        Assert.Null(saved.NewGroup);
    }

    // ADR-012, rule 14.
    [Fact]
    public async Task Only_the_first_project_of_a_group_reports_it_as_new_with_the_groups_that_existed()
    {
        _notes.Add("projects/zeta/website/overview.md", "x");
        _notes.Add("projects/beta/store/overview.md", "x");
        _notes.Add("projects/engrama/overview.md", "x");

        var first = ResultAssert.Success(await SaveAsync(new("Billing", "project", "x", null, null, Group: "acme")));
        var second = ResultAssert.Success(await SaveAsync(new("Payroll", "project", "x", null, null, Group: "acme")));

        Assert.NotNull(first.NewGroup);
        Assert.Equal("acme", first.NewGroup.Name);
        Assert.Equal(["beta", "zeta"], first.NewGroup.Existing);
        Assert.Equal("projects/acme/payroll/overview-payroll.md", second.Path.Value);
        Assert.Null(second.NewGroup);
    }

    // ADR-012, rule 12.
    [Theory]
    [InlineData("Deploy", "runbook", "acme", "`group` is only for notes of type `project`")]
    [InlineData("Wiki", "wiki", "acme", "a wiki page names neither a project nor a group")]
    [InlineData("Billing", "project", "a/b", "lowercase letters, digits and hyphens, such as `a-b`")]
    [InlineData("Billing", "project", "Acme", "lowercase letters, digits and hyphens, such as `acme`")]
    [InlineData("Billing", "project", "billing", "`group` has the name of the project being created")]
    [InlineData("Billing", "project", "wiki", "`group` is `wiki`, a name reserved")]
    [InlineData("References", "project", null, "the project `references`, a name reserved")]
    [InlineData("References", "project", "acme", "the project `references`, a name reserved")]
    [InlineData("Wiki", "project", null, "the project `wiki`, a name reserved")]
    [InlineData("Beta", "project", null, "set `group` to `beta`")]
    [InlineData("Billing", "project", "engrama", "`engrama` is an existing project, in `projects/engrama`")]
    [InlineData("Billing", "project", "store", "`store` is an existing project, in `projects/beta/store`")]
    public async Task Refuses_a_group_or_project_name_that_cannot_be_used(string title, string type, string? group, string correction)
    {
        _notes.Add("projects/engrama/overview.md", "x");
        _notes.Add("projects/beta/store/overview.md", "x");

        var message = ResultAssert.Invalid(await SaveAsync(new(title, type, "x", null, null, Group: group)));

        Assert.Contains(correction, message, StringComparison.Ordinal);
        Assert.Equal(2, _notes.Notes.Count);
    }

    // ADR-012, rule 13.
    [Fact]
    public async Task Refuses_a_group_for_an_existing_project_without_an_overview()
    {
        _notes.Add("projects/legacy-app/notes/ideas.md", "x");

        var message = ResultAssert.Invalid(await SaveAsync(new("Legacy app", "project", "x", null, null, Group: "acme")));

        Assert.Contains("already exists in `projects/legacy-app`", message, StringComparison.Ordinal);
        Assert.Contains("Omit `group`", message, StringComparison.Ordinal);
        Assert.Single(_notes.Notes);
    }

    // ADR-014, rule 8.
    [Theory]
    [InlineData("projects/acme/billing/overview.md", null)]
    [InlineData("projects/acme/billing/overview.md", "acme")]
    [InlineData("projects/acme/billing/overview.md", "beta")]
    [InlineData("projects/billing/overview.md", null)]
    [InlineData("projects/billing/overview.md", "acme")]
    [InlineData("projects/acme/billing/overview-billing.md", null)]
    [InlineData("projects/acme/billing/overview-billing.md", "acme")]
    [InlineData("projects/acme/billing/overview-billing.md", "beta")]
    [InlineData("projects/billing/overview-billing.md", null)]
    [InlineData("projects/billing/overview-billing.md", "acme")]
    public async Task Refuses_a_project_that_already_has_an_overview_whatever_the_group(string existing, string? group)
    {
        _notes.Add(existing, "old");

        var result = await SaveAsync(new("Billing", "project", "new", null, null, Group: group));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains($"`{existing}`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`update_note`", failure.Message, StringComparison.Ordinal);
        Assert.Equal("old", Assert.Single(_notes.Notes).Value.Content);
        Assert.Equal(1, _notes.Lists);
    }

    // ADR-014, rule 8.
    [Theory]
    [InlineData("Billing", "project", null, null, "projects/billing", "overview-billing.md")]
    [InlineData("Billing", "project", null, "acme", "projects/acme/billing", "overview-billing.md")]
    [InlineData("Acme", "wiki", "empresa", null, "empresas/acme", "overview-acme.md")]
    public async Task A_folder_with_both_overviews_cites_the_one_with_the_name_of_the_folder(
        string title, string type, string? tag, string? group, string folder, string expected)
    {
        _notes.Add($"{folder}/overview.md", "old");
        _notes.Add($"{folder}/{expected}", "old");

        var result = await SaveAsync(new(title, type, "new", tag is null ? null : [tag], null, Group: group));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains($"`{folder}/{expected}`", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("overview.md", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, _notes.Notes.Count);
        Assert.All(_notes.Notes.Values, note => Assert.Equal("old", note.Content));
    }

    // ADR-014, rule 5: the refusal must not depend on the write, which would create the old name again.
    [Fact]
    public async Task An_overview_deleted_while_saving_is_not_created_again_with_the_old_name()
    {
        _notes.Add("projects/billing/overview.md", "old");
        var handler = new SaveNoteHandler(
            new DeletingAfterReadRepository(_notes), new FixedTimeProvider(DateTimeOffset.UnixEpoch), new KeywordRelatedNotes());

        var result = await handler.HandleAsync(new("Billing", "project", "new", null, null), TestContext.Current.CancellationToken);

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Empty(_notes.Notes);
    }

    // Only projects and the subjects of the wiki have an overview (ADR-014, rule 1).
    [Theory]
    [InlineData("Overview notes", "note", "notes/overview.md", "notes/overview-notes.md")]
    [InlineData("Wiki", "wiki", "overview.md", "wiki.md")]
    public async Task A_note_called_overview_does_not_stop_a_note_that_is_not_one(string title, string type, string existing, string expected)
    {
        _notes.Add(existing, "x");

        var saved = ResultAssert.Success(await SaveAsync(new(title, type, "x", null, null)));

        Assert.Equal(expected, saved.Path.Value);
    }

    // ADR-014, rule 3: the name of the file passes the limit of 80 characters of the folder.
    [Theory]
    [InlineData("project", null, "projects")]
    [InlineData("wiki", "empresa", "empresas")]
    public async Task An_overview_in_a_folder_with_the_longest_name_is_created_and_updated(string type, string? tag, string parent)
    {
        var name = new string('a', 80);

        var saved = ResultAssert.Success(await SaveAsync(new(name, type, "Before", tag is null ? null : [tag], null)));
        var content = _notes.Notes[saved.Path.Value].Content.Replace("Before", "After", StringComparison.Ordinal);
        var updated = ResultAssert.Success(await new UpdateNoteHandler(_notes, new KeywordRelatedNotes()).HandleAsync(
            new(saved.Path.Value, content, saved.Revision), TestContext.Current.CancellationToken));

        Assert.Equal($"{parent}/{name}/overview-{name}.md", saved.Path.Value);
        Assert.Equal(saved.Path, updated.Path);
        Assert.EndsWith("After\n", Assert.Single(_notes.Notes).Value.Content, StringComparison.Ordinal);
    }

    // ADR-012, rule 6: only a new group is refused.
    [Fact]
    public async Task An_existing_group_with_a_reserved_name_still_receives_projects()
    {
        _notes.Add("projects/studies/algebra/overview.md", "x");

        var saved = ResultAssert.Success(await SaveAsync(new("Geometry", "project", "x", null, null, Group: "studies")));

        Assert.Equal("projects/studies/geometry/overview-geometry.md", saved.Path.Value);
        Assert.Null(saved.NewGroup);
    }

    // ADR-013, rules 3 and 5: only the category decides the folder, among any other tags.
    [Theory]
    [InlineData("conceito", "conceitos/acme/overview-acme.md")]
    [InlineData("pessoa", "pessoas/acme/overview-acme.md")]
    [InlineData("empresa", "empresas/acme/overview-acme.md")]
    [InlineData("ferramenta", "ferramentas/acme/overview-acme.md")]
    [InlineData("processo", "processos/acme/overview-acme.md")]
    [InlineData(" #Empresa ", "empresas/acme/overview-acme.md")]
    public async Task Saves_a_wiki_page_in_the_folder_of_its_category(string category, string expected)
    {
        var saved = ResultAssert.Success(await SaveAsync(new("Acme", "wiki", "## Summary\n", ["cliente", category], null)));

        Assert.Equal(expected, saved.Path.Value);
        Assert.Equal(expected, Assert.Single(_notes.Notes).Key);
    }

    // ADR-013, rule 6.
    [Theory]
    [InlineData("Wiki", null, "wiki.md")]
    [InlineData(" WIKI! ", "inicio", "wiki.md")]
    [InlineData("Wiki", "conceito", "conceitos/wiki/overview-wiki.md")]
    public async Task Only_the_title_wiki_without_a_category_saves_the_main_page(string title, string? tag, string expected)
    {
        var saved = ResultAssert.Success(await SaveAsync(new(title, "wiki", "## Summary\n", tag is null ? null : [tag], null)));

        Assert.Equal(expected, saved.Path.Value);
    }

    // ADR-013, rule 7.
    [Theory]
    [InlineData("mTLS", new string[0], "`tags` must have the category")]
    [InlineData("mTLS", new[] { "conceitos" }, "`tags` must have the category")]
    [InlineData("Acme", new[] { "empresa", "#Conceito" }, "more than one wiki category: `conceito`, `empresa`.")]
    [InlineData("Wiki", new[] { "empresa", "conceito" }, "more than one wiki category: `conceito`, `empresa`.")]
    public async Task Refuses_a_wiki_page_without_exactly_one_category(string title, string[] tags, string problem)
    {
        var message = ResultAssert.Invalid(await SaveAsync(new(title, "wiki", "x", tags, null)));

        Assert.Contains(problem, message, StringComparison.Ordinal);
        Assert.Contains("one of `conceito`, `pessoa`, `empresa`, `ferramenta`, `processo`", message, StringComparison.Ordinal);
        Assert.Contains("main page of the wiki", message, StringComparison.Ordinal);
        Assert.Contains("\"Wiki\"", message, StringComparison.Ordinal);
        Assert.Empty(_notes.Notes);
    }

    // ADR-013, rule 7: any project gets this one problem, never the advice to create it or to correct its name.
    [Theory]
    [InlineData("Acme", "empresa", "billing")]
    [InlineData("Acme", "empresa", "website")]
    [InlineData("Acme", "empresa", "Web Site")]
    [InlineData("Wiki", "inicio", "billing")]
    public async Task Refuses_a_wiki_page_with_a_project_whether_or_not_it_exists(string title, string tag, string project)
    {
        _notes.Add("projects/billing/overview.md", "x");

        var message = ResultAssert.Invalid(await SaveAsync(new(title, "wiki", "x", [tag], project)));

        Assert.Contains("a project has no wiki page, and `wiki.md` links to its overview", message, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", message, StringComparison.Ordinal);
        Assert.Single(_notes.Notes);
    }

    [Fact]
    public async Task Reports_the_problems_of_a_wiki_page_with_the_others()
    {
        var message = ResultAssert.Invalid(await SaveAsync(new("mTLS", "wiki", null, null, "billing")));

        Assert.Contains("`tags` must have the category", message, StringComparison.Ordinal);
        Assert.Contains("a project has no wiki page", message, StringComparison.Ordinal);
        Assert.Contains("`body` is required", message, StringComparison.Ordinal);
    }

    // ADR-013, rule 7: there is only one main page, so the message must not suggest another title.
    [Fact]
    public async Task Refuses_a_second_main_page_of_the_wiki()
    {
        _notes.Add("wiki.md", "old");

        var result = await SaveAsync(new("Wiki", "wiki", "new", null, null));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains("`wiki.md`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`read_note`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`update_note`", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("title", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("old", Assert.Single(_notes.Notes).Value.Content);
    }

    // The subject "Wiki" is not the main page, so it gets the usual message too.
    [Theory]
    [InlineData("Acme", "empresa", "empresas/acme/overview.md")]
    [InlineData("Acme", "empresa", "empresas/acme/overview-acme.md")]
    [InlineData("Wiki", "conceito", "conceitos/wiki/overview.md")]
    [InlineData("Wiki", "conceito", "conceitos/wiki/overview-wiki.md")]
    public async Task A_taken_subject_of_a_category_cites_its_page_and_suggests_a_more_specific_title(string title, string category, string path)
    {
        _notes.Add(path, "old");

        var result = await SaveAsync(new(title, "wiki", "new", [category], null));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains($"`{path}`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("more specific title", failure.Message, StringComparison.Ordinal);
        Assert.Equal("old", Assert.Single(_notes.Notes).Value.Content);
        Assert.Equal(1, _notes.Lists);
    }

    // ADR-013, rules 13 and 15. A link in another note does not make up for the one missing from `wiki.md`.
    [Theory]
    [InlineData("---\ntitle: Wiki\ntype: wiki\n---\n\n- [[empresas/other/overview|Other]]\n")]
    [InlineData("---\ntitle: [\n---\n\nWritten by hand\n")]
    public async Task A_new_wiki_page_without_a_link_in_the_main_page_gives_the_link_to_add(string main)
    {
        _notes.Add("wiki.md", main);
        _notes.Add("notes/customers.md", "[[empresas/acme/overview-acme|Acme]]");

        var saved = ResultAssert.Success(await SaveAsync(new("Acme", "wiki", "## Summary\n", ["empresa"], null)));

        Assert.Equal(new MissingWikiEntry("[[empresas/acme/overview-acme|Acme]]"), saved.MissingWikiEntry);
        Assert.Equal(main, _notes.Notes["wiki.md"].Content);
    }

    [Fact]
    public async Task The_link_to_add_leaves_out_a_title_that_would_break_it()
    {
        _notes.Add("wiki.md", "x");

        var saved = ResultAssert.Success(await SaveAsync(new("Acme [beta]", "wiki", "x", ["empresa"], null)));

        Assert.Equal("[[empresas/acme-beta/overview-acme-beta|empresas/acme-beta/overview-acme-beta]]", saved.MissingWikiEntry?.Link);
    }

    [Fact]
    public async Task A_new_wiki_page_already_linked_by_path_in_the_main_page_has_no_missing_entry()
    {
        _notes.Add("wiki.md", "- [[empresas/acme/overview-acme|Our customer]]\n");

        var saved = ResultAssert.Success(await SaveAsync(new("Acme", "wiki", "x", ["empresa"], null)));

        Assert.Null(saved.MissingWikiEntry);
        Assert.Empty(saved.Waiting);
    }

    // ADR-013, rule 13: the list of waiting notes already says what to do.
    [Fact]
    public async Task A_main_page_waiting_for_the_new_page_is_only_listed_as_waiting()
    {
        _notes.Add("wiki.md", "- [[Acme]]\n");

        var saved = ResultAssert.Success(await SaveAsync(new("Acme", "wiki", "x", ["empresa"], null)));

        Assert.Equal("wiki.md", Assert.Single(saved.Waiting).Value);
        Assert.Null(saved.MissingWikiEntry);
    }

    // An ambiguous link leads nowhere, so `wiki.md` is not waiting and the entry is still missing.
    [Fact]
    public async Task An_ambiguous_link_in_the_main_page_does_not_count_as_the_entry()
    {
        _notes.Add("wiki.md", "- [[Acme]]\n");
        _notes.Add("references/acme.md", "---\ntitle: Acme\ntype: reference\ncreated: 2026-12-01\n---\n\nx\n");

        var saved = ResultAssert.Success(await SaveAsync(new("Acme", "wiki", "x", ["empresa"], null)));

        Assert.Empty(saved.Waiting);
        Assert.Equal("[[empresas/acme/overview-acme|Acme]]", saved.MissingWikiEntry?.Link);
    }

    // ADR-013, rule 14. A page in the old layout is not the main page.
    [Fact]
    public async Task A_new_wiki_page_without_a_main_page_reports_that_it_does_not_exist()
    {
        _notes.Add("wiki/wiki.md", "[[empresas/acme/overview-acme|Acme]]");

        var saved = ResultAssert.Success(await SaveAsync(new("Acme", "wiki", "x", ["empresa"], null)));

        Assert.Equal(new MissingWikiEntry(Link: null), saved.MissingWikiEntry);
        Assert.False(_notes.Notes.ContainsKey("wiki.md"));
    }

    [Fact]
    public async Task The_main_page_and_notes_of_other_types_have_no_missing_entry()
    {
        var before = ResultAssert.Success(await SaveAsync(new("Invoice rules", "reference", "x", null, null)));
        var main = ResultAssert.Success(await SaveAsync(new("Wiki", "wiki", "x", null, null)));
        var after = ResultAssert.Success(await SaveAsync(new("Tax rules", "reference", "x", ["empresa"], null)));

        Assert.Null(before.MissingWikiEntry);
        Assert.Null(main.MissingWikiEntry);
        Assert.Null(after.MissingWikiEntry);
    }

    private Task<Engrama.Core.Result<SavedNote>> SaveAsync(SaveNoteCommand command) =>
        _handler.HandleAsync(command, TestContext.Current.CancellationToken);

    /// <summary>
    /// Every note disappears right after it is read, as when someone deletes it before the write.
    /// </summary>
    private sealed class DeletingAfterReadRepository(InMemoryNoteRepository inner) : INoteRepository
    {
        public Task<IReadOnlyList<NotePath>> ListAsync(CancellationToken cancellationToken) => inner.ListAsync(cancellationToken);

        public async Task<Engrama.Core.Result<StoredNote>> ReadAsync(NotePath path, CancellationToken cancellationToken)
        {
            var read = await inner.ReadAsync(path, cancellationToken);
            inner.Remove(path.Value);
            return read;
        }

        public Task<Engrama.Core.Result<StoredNote>> CreateAsync(
            NotePath path, string content, string title, CancellationToken cancellationToken) =>
            inner.CreateAsync(path, content, title, cancellationToken);

        public Task<Engrama.Core.Result<StoredNote>> UpdateAsync(
            NotePath path, string content, string expectedRevision, string title, CancellationToken cancellationToken) =>
            inner.UpdateAsync(path, content, expectedRevision, title, cancellationToken);
    }
}
