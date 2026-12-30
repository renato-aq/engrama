using Engrama.Core.Notes;
using Engrama.Core.Notes.ListNotes;
using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Notes.UpdateNote;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

// ADR-010: project kinds.
public class ProjectKindTests
{
    private static readonly DateOnly _today = new(2026, 12, 21);
    private static readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));

    private readonly InMemoryNoteRepository _notes = new();

    // Rules 1 to 5: the field.
    [Theory]
    [InlineData("software", ProjectKind.Software)]
    [InlineData(" goal ", ProjectKind.Goal)]
    public void A_project_accepts_a_known_kind(string kind, ProjectKind expected)
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create("Marathon", "project", null, "marathon", null, _today, kind));

        Assert.Equal(expected, metadata.Kind);
        Assert.Equal(expected, metadata.ProjectKind);
    }

    [Fact]
    public void A_project_without_a_kind_is_software()
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create("Payments", "project", null, "payments", null, _today));

        Assert.Null(metadata.Kind);
        Assert.Equal(ProjectKind.Software, metadata.ProjectKind);
    }

    [Fact]
    public void An_unknown_kind_is_refused_with_the_known_ones()
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create("Marathon", "project", null, "marathon", null, _today, "personal"));

        Assert.Contains("`kind` has an unknown value. Use one of: `software`, `goal`.", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("runbook")]
    [InlineData("note")]
    [InlineData("plan")]
    public void A_kind_on_another_type_is_refused(string type)
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create("Title", type, null, null, null, _today, "goal"));

        Assert.Contains("`kind` is only for notes of type `project`", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_and_writes_the_kind_of_an_overview()
    {
        const string Overview = "---\ntitle: Marathon\ntype: project\nproject: marathon\nkind: goal\ncreated: 2026-12-21\n---\n\n## Goal\n";

        var note = ResultAssert.Success(NoteMarkdown.Parse(Overview));

        Assert.Equal(ProjectKind.Goal, note.Metadata.Kind);
        Assert.Equal(Overview, NoteMarkdown.Write(note));
    }

    [Fact]
    public void An_existing_overview_without_the_field_still_parses_and_is_written_without_it()
    {
        const string Overview = "---\ntitle: Payments Gateway\ntype: project\nproject: payments-gateway\ncreated: 2026-12-02\n---\n\n## Overview\n";

        var note = ResultAssert.Success(NoteMarkdown.Parse(Overview));

        Assert.Equal(ProjectKind.Software, note.Metadata.ProjectKind);
        Assert.Equal(Overview, NoteMarkdown.Write(note));
    }

    [Fact]
    public void A_kind_on_a_runbook_makes_its_front_matter_invalid()
    {
        Assert.Contains(
            "`kind` is only for notes of type `project`",
            ResultAssert.Invalid(NoteMarkdown.Parse("---\ntitle: Deploy\ntype: runbook\nkind: goal\ncreated: 2026-12-21\n---\n\nx\n")),
            StringComparison.Ordinal);
    }

    // Rule 9: a template per kind.
    [Fact]
    public void Each_kind_has_its_overview_template()
    {
        Assert.Equal(["Overview", "My role", "Stack", "Links", "Current status"], NoteTemplates.SectionsOf(NoteType.Project));
        Assert.Equal(["Overview", "My role", "Stack", "Links", "Current status"], NoteTemplates.SectionsOf(NoteType.Project, ProjectKind.Software));
        Assert.Equal(["Goal", "Why it matters", "Milestones", "Current status", "Links"], NoteTemplates.SectionsOf(NoteType.Project, ProjectKind.Goal));
        Assert.Equal(NoteTemplates.SectionsOf(NoteType.Runbook), NoteTemplates.SectionsOf(NoteType.Runbook, ProjectKind.Goal));
    }

    // Review finding 1: the kind is explained once, in the instructions, not again in the project guidance.
    [Fact]
    public void The_guidance_of_a_project_does_not_explain_the_kind_again()
    {
        var guidance = NoteTypes.GuidanceOf(NoteType.Project).WhenToUse;

        Assert.DoesNotContain("software", guidance, StringComparison.Ordinal);
        Assert.DoesNotContain("goal", guidance, StringComparison.Ordinal);
    }

    // Rules 6 and 7: saving.
    [Theory]
    [InlineData(null, null, "software")]
    [InlineData("goal", null, "goal")]
    [InlineData(null, ProjectKind.Goal, "goal")]
    [InlineData("software", ProjectKind.Goal, "software")]
    public async Task A_saved_overview_always_has_its_kind_written(string? kind, ProjectKind? baseDefault, string expected)
    {
        var defaults = baseDefault is { } value ? new NoteDefaults(value) : null;

        var saved = ResultAssert.Success(await Save(defaults).HandleAsync(new("Run a marathon", "project", "## Goal", null, null, null, kind), TestContext.Current.CancellationToken));

        Assert.Contains($"\nkind: {expected}\n", _notes.Notes[saved.Path.Value].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_a_kind_with_another_type_is_refused()
    {
        var message = ResultAssert.Invalid(await Save(null).HandleAsync(new("Deploy", "runbook", "x", null, null, null, "goal"), TestContext.Current.CancellationToken));

        Assert.Contains("`kind` is only for notes of type `project`", message, StringComparison.Ordinal);
        Assert.Empty(_notes.Notes);
    }

    [Fact]
    public async Task The_default_of_the_base_applies_only_to_projects()
    {
        var saved = ResultAssert.Success(await Save(new NoteDefaults(ProjectKind.Goal)).HandleAsync(new("Deploy", "runbook", "x", null, null), TestContext.Current.CancellationToken));

        Assert.DoesNotContain("kind:", _notes.Notes[saved.Path.Value].Content, StringComparison.Ordinal);
    }

    // Rule 8: updating.
    [Fact]
    public async Task Updating_may_change_the_kind()
    {
        _notes.Add("projects/engrama/overview.md", Overview("Engrama", "engrama", "software"));

        await UpdateAsync("projects/engrama/overview.md", Overview("Engrama", "engrama", "goal"));

        Assert.Contains("kind: goal", _notes.Notes["projects/engrama/overview.md"].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Updating_cannot_remove_the_kind()
    {
        _notes.Add("projects/marathon/overview.md", Overview("Marathon", "marathon", "goal"));

        var message = ResultAssert.Invalid(await TryUpdateAsync("projects/marathon/overview.md", Overview("Marathon", "marathon", null)));

        Assert.Contains("`kind` must stay in the front matter of a project overview: keep `kind: goal`", message, StringComparison.Ordinal);
        Assert.Contains("kind: goal", _notes.Notes["projects/marathon/overview.md"].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_overview_without_the_field_may_stay_without_it_or_gain_it()
    {
        _notes.Add("projects/payments/overview.md", Overview("Payments", "payments", null));

        await UpdateAsync("projects/payments/overview.md", Overview("Payments", "payments", null).Replace("Body", "More", StringComparison.Ordinal));
        await UpdateAsync("projects/payments/overview.md", Overview("Payments", "payments", "goal"));

        Assert.Contains("kind: goal", _notes.Notes["projects/payments/overview.md"].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_other_protected_fields_stay_protected()
    {
        _notes.Add("projects/marathon/overview.md", Overview("Marathon", "marathon", "goal"));
        var changed = Overview("Marathon", "running", "software")
            .Replace("created: 2026-12-01", "created: 2026-12-21", StringComparison.Ordinal);

        var message = ResultAssert.Invalid(await TryUpdateAsync("projects/marathon/overview.md", changed));

        Assert.Contains("`created` must stay `2026-12-01`", message, StringComparison.Ordinal);
        Assert.Contains("`project` must stay `marathon`", message, StringComparison.Ordinal);
        Assert.DoesNotContain("`kind`", message, StringComparison.Ordinal);
    }

    // Rule 12: listing by kind.
    [Theory]
    [InlineData("goal", null, new[] { "projects/marathon/notes/shoes.md", "projects/marathon/overview.md" })]
    [InlineData("goal", "project", new[] { "projects/marathon/overview.md" })]
    [InlineData("software", null, new[] { "projects/legacy/notes/x.md", "projects/legacy/overview.md", "projects/payments/overview.md", "projects/payments/runbooks/deploy.md" })]
    [InlineData("software", "project", new[] { "projects/legacy/overview.md", "projects/payments/overview.md" })]
    public async Task Lists_the_notes_of_the_projects_of_a_kind(string kind, string? type, string[] expected)
    {
        AddProjects();

        var list = ResultAssert.Success(await new ListNotesHandler(_notes).HandleAsync(new(null, type, null, null, null, null, kind), TestContext.Current.CancellationToken));

        Assert.Equal(expected, list.Notes.Select(note => note.Path.Value));
        Assert.Equal(1, _notes.Lists);
    }

    // Review finding 3: the overview Engrama writes decides the kind of its project, even when a copy with
    // another kind sorts before it. The copy is a note of that project, so it is listed with it.
    [Theory]
    [InlineData("goal", "project", new[] { "projects/twice/overview-copy.md", "projects/twice/overview.md" })]
    [InlineData("goal", null, new[] { "projects/twice/notes/x.md", "projects/twice/overview-copy.md", "projects/twice/overview.md" })]
    [InlineData("software", "project", new string[0])]
    [InlineData("software", null, new string[0])]
    public async Task The_kind_comes_from_projects_overview_md_when_a_project_has_several(string kind, string? type, string[] expected)
    {
        _notes.Add("projects/twice/overview.md", Overview("Twice", "twice", "goal"));
        _notes.Add("projects/twice/overview-copy.md", Overview("Twice copy", "twice", "software"));
        _notes.Add("projects/twice/notes/x.md", "---\ntitle: X\ntype: note\nproject: twice\ncreated: 2026-12-01\n---\n\nx\n");

        var list = ResultAssert.Success(await new ListNotesHandler(_notes).HandleAsync(new(null, type, null, null, null, null, kind), TestContext.Current.CancellationToken));

        Assert.Equal(expected, list.Notes.Select(note => note.Path.Value));
    }

    [Fact]
    public async Task An_invalid_overview_md_leaves_the_kind_to_the_next_overview()
    {
        _notes.Add("projects/twice/overview.md", "---\ntitle: Twice\ntype: project\n---\n\nNo valid front matter.\n");
        _notes.Add("projects/twice/overview-copy.md", Overview("Twice copy", "twice", "goal"));

        var list = ResultAssert.Success(await new ListNotesHandler(_notes).HandleAsync(new(null, null, null, null, null, null, "goal"), TestContext.Current.CancellationToken));

        Assert.Equal(["projects/twice/overview-copy.md"], list.Notes.Select(note => note.Path.Value));
    }

    [Fact]
    public async Task Without_overview_md_the_first_overview_in_path_order_counts()
    {
        _notes.Add("projects/hand/b-overview.md", Overview("Hand", "hand", "software"));
        _notes.Add("projects/hand/a-overview.md", Overview("Hand", "hand", "goal"));

        var list = ResultAssert.Success(await new ListNotesHandler(_notes).HandleAsync(new(null, null, null, "hand", null, null, "goal"), TestContext.Current.CancellationToken));

        Assert.Equal(["projects/hand/a-overview.md", "projects/hand/b-overview.md"], list.Notes.Select(note => note.Path.Value));
    }

    // Review finding 4: an overview written by hand without `project` belongs to its folder.
    [Theory]
    [InlineData("project", new[] { "projects/noproj/overview.md" })]
    [InlineData(null, new[] { "projects/noproj/notes/x.md", "projects/noproj/overview.md" })]
    public async Task An_overview_without_a_project_field_belongs_to_its_folder(string? type, string[] expected)
    {
        _notes.Add("projects/noproj/overview.md", "---\ntitle: No project\ntype: project\nkind: goal\ncreated: 2026-12-01\n---\n\nBody\n");
        _notes.Add("projects/noproj/notes/x.md", "---\ntitle: X\ntype: note\nproject: noproj\ncreated: 2026-12-01\n---\n\nx\n");
        _notes.Add("notes/loose.md", "---\ntitle: Loose\ntype: note\ncreated: 2026-12-01\n---\n\nx\n");

        var list = ResultAssert.Success(await new ListNotesHandler(_notes).HandleAsync(new(null, type, null, null, null, null, "goal"), TestContext.Current.CancellationToken));

        Assert.Equal(expected, list.Notes.Select(note => note.Path.Value));
    }

    // ADR-012, rule 17: the overview may be inside a group.
    [Fact]
    public async Task Lists_the_notes_of_a_project_in_a_group_by_its_own_kind()
    {
        _notes.Add("projects/acme/billing/a-draft.md", Overview("Billing draft", "billing", "software"));
        _notes.Add("projects/acme/billing/overview.md", Overview("Billing", "billing", "goal"));
        _notes.Add("projects/acme/billing/notes/x.md", ProjectNote("billing"));
        _notes.Add("projects/acme/website/overview.md", Overview("Website", "website", "software"));
        _notes.Add("projects/acme/website/notes/y.md", ProjectNote("website"));

        Assert.Equal(
            ["projects/acme/billing/a-draft.md", "projects/acme/billing/notes/x.md", "projects/acme/billing/overview.md"],
            await PathsOfKindAsync("goal"));
    }

    // The overview is outside the folder, and still decides the kind of the notes inside it.
    [Fact]
    public async Task The_folder_filter_does_not_hide_the_overview_that_decides_the_kind()
    {
        _notes.Add("projects/acme/billing/overview.md", OverviewWithoutProject("goal"));
        _notes.Add("projects/acme/billing/notes/x.md", ProjectNote("billing"));

        Assert.Equal(["projects/acme/billing/notes/x.md"], await PathsOfKindAsync("goal", "projects/acme/billing/notes"));
    }

    [Fact]
    public async Task An_overview_without_a_project_field_in_a_group_belongs_to_the_project_and_not_to_the_group()
    {
        _notes.Add("projects/acme/billing/overview.md", OverviewWithoutProject("goal"));
        _notes.Add("projects/acme/billing/notes/x.md", ProjectNote("billing"));
        _notes.Add("notes/by-hand.md", ProjectNote("acme"));

        Assert.Equal(["projects/acme/billing/notes/x.md", "projects/acme/billing/overview.md"], await PathsOfKindAsync("goal"));
    }

    [Fact]
    public async Task An_overview_without_a_project_field_outside_the_projects_of_a_group_has_no_project()
    {
        _notes.Add("projects/acme/about.md", OverviewWithoutProject("goal"));
        _notes.Add("projects/acme/billing/overview.md", Overview("Billing", "billing", "software"));

        Assert.Empty(await PathsOfKindAsync("goal"));
    }

    [Theory]
    [InlineData("goal", "software", "goal")]
    [InlineData("software", "goal", "software")]
    public async Task The_first_overview_in_path_order_decides_for_a_project_in_two_folders(string first, string second, string expected)
    {
        _notes.Add("projects/billing/overview.md", Overview("Billing", "billing", second));
        _notes.Add("projects/acme/billing/overview.md", Overview("Billing", "billing", first));

        Assert.Equal(["projects/acme/billing/overview.md", "projects/billing/overview.md"], await PathsOfKindAsync(expected));
    }

    // The valid overview.md of the second folder comes before any other overview, even one in the first folder.
    [Fact]
    public async Task An_invalid_overview_in_the_first_folder_leaves_the_kind_to_the_second()
    {
        _notes.Add("projects/acme/billing/overview.md", "---\ntitle: Billing\ntype: project\n---\n\nNo valid front matter.\n");
        _notes.Add("projects/acme/billing/overview-copy.md", Overview("Billing copy", "billing", "software"));
        _notes.Add("projects/billing/overview.md", Overview("Billing", "billing", "goal"));

        Assert.Equal(["projects/acme/billing/overview-copy.md", "projects/billing/overview.md"], await PathsOfKindAsync("goal"));
    }

    // ADR-014, rule 9. The other note of type project sorts first, so it would decide if the name did not count.
    [Theory]
    [InlineData("projects/billing", "a-draft.md")]
    [InlineData("projects/billing", "overview-archived.md")]
    [InlineData("projects/billing", "archive/overview-billing.md")]
    [InlineData("projects/acme/billing", "a-draft.md")]
    public async Task The_kind_comes_from_the_overview_with_the_name_of_its_folder(string folder, string other)
    {
        _notes.Add($"{folder}/{other}", Overview("Billing draft", "billing", "software"));
        _notes.Add($"{folder}/overview-billing.md", Overview("Billing", "billing", "goal"));

        Assert.Equal([$"{folder}/{other}", $"{folder}/overview-billing.md"], await PathsOfKindAsync("goal"));
    }

    [Theory]
    [InlineData("projects/billing")]
    [InlineData("projects/acme/billing")]
    public async Task The_overview_with_the_name_of_its_folder_decides_the_kind_before_overview_md(string folder)
    {
        _notes.Add($"{folder}/overview.md", Overview("Billing", "billing", "software"));
        _notes.Add($"{folder}/overview-billing.md", Overview("Billing", "billing", "goal"));

        Assert.Equal([$"{folder}/overview-billing.md", $"{folder}/overview.md"], await PathsOfKindAsync("goal"));
    }

    [Fact]
    public async Task An_invalid_overview_with_the_name_of_its_folder_leaves_the_kind_to_overview_md()
    {
        _notes.Add("projects/billing/a-draft.md", Overview("Billing draft", "billing", "software"));
        _notes.Add("projects/billing/overview-billing.md", "---\ntitle: Billing\ntype: project\n---\n\nNo valid front matter.\n");
        _notes.Add("projects/billing/overview.md", Overview("Billing", "billing", "goal"));

        Assert.Equal(["projects/billing/a-draft.md", "projects/billing/overview.md"], await PathsOfKindAsync("goal"));
    }

    [Fact]
    public async Task An_unknown_kind_filter_is_refused()
    {
        Assert.Contains("`kind` has an unknown value", ResultAssert.Invalid(await new ListNotesHandler(_notes).HandleAsync(new(null, null, null, null, null, null, "personal"), TestContext.Current.CancellationToken)), StringComparison.Ordinal);
    }

    private void AddProjects()
    {
        _notes.Add("projects/marathon/overview.md", Overview("Marathon", "marathon", "goal"));
        _notes.Add("projects/marathon/notes/shoes.md", "---\ntitle: Shoes\ntype: note\nproject: marathon\ncreated: 2026-12-01\n---\n\nx\n");
        _notes.Add("projects/payments/overview.md", Overview("Payments", "payments", "software"));
        _notes.Add("projects/payments/runbooks/deploy.md", "---\ntitle: Deploy\ntype: runbook\nproject: payments\ncreated: 2026-12-01\n---\n\nx\n");
        _notes.Add("projects/legacy/overview.md", Overview("Legacy", "legacy", null));
        _notes.Add("projects/legacy/notes/x.md", "---\ntitle: X\ntype: note\nproject: legacy\ncreated: 2026-12-01\n---\n\nx\n");
        _notes.Add("projects/broken/overview.md", "---\ntitle: Broken\ntype: project\n---\n\nNo valid front matter.\n");
        _notes.Add("projects/broken/notes/y.md", "---\ntitle: Y\ntype: note\nproject: broken\ncreated: 2026-12-01\n---\n\nx\n");
        _notes.Add("notes/loose.md", "---\ntitle: Loose\ntype: note\ncreated: 2026-12-01\n---\n\nx\n");
    }

    private async Task<IEnumerable<string>> PathsOfKindAsync(string kind, string? folder = null) =>
        ResultAssert.Success(await new ListNotesHandler(_notes).HandleAsync(new(folder, null, null, null, null, null, kind), TestContext.Current.CancellationToken))
            .Notes.Select(note => note.Path.Value);

    private SaveNoteHandler Save(NoteDefaults? defaults) => new(_notes, _time, new KeywordRelatedNotes(), defaults);

    private async Task UpdateAsync(string path, string content) => ResultAssert.Success(await TryUpdateAsync(path, content));

    private Task<Result<SavedNote>> TryUpdateAsync(string path, string content) =>
        new UpdateNoteHandler(_notes, new KeywordRelatedNotes())
            .HandleAsync(new(path, content, _notes.Notes[path].Revision), TestContext.Current.CancellationToken);

    private static string OverviewWithoutProject(string kind) =>
        $"---\ntitle: By hand\ntype: project\nkind: {kind}\ncreated: 2026-12-01\n---\n\nBody\n";

    private static string ProjectNote(string project) =>
        $"---\ntitle: X\ntype: note\nproject: {project}\ncreated: 2026-12-01\n---\n\nx\n";

    private static string Overview(string title, string project, string? kind) =>
        $"---\ntitle: {title}\ntype: project\nproject: {project}\n{(kind is null ? "" : $"kind: {kind}\n")}created: 2026-12-01\n---\n\nBody\n";
}
