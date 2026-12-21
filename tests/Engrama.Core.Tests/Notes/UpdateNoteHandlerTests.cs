using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.UpdateNote;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class UpdateNoteHandlerTests
{
    private const string Path = "projects/payments/runbooks/deploy.md";
    private const string Original =
        "---\ntitle: Deploy\ntype: runbook\nproject: payments\ncreated: 2026-12-01\naliases: [ship]\n---\n\nv1\n";

    private readonly InMemoryNoteRepository _notes = new();

    public UpdateNoteHandlerTests()
    {
        _notes.Add(Path, Original);
    }

    private string Revision => _notes.Notes[Path].Revision;

    [Fact]
    public async Task Stores_the_text_as_received()
    {
        var content = Original.Replace("title: Deploy", "title: Deploying", StringComparison.Ordinal).Replace("v1", "v2", StringComparison.Ordinal);

        var saved = ResultAssert.Success(await UpdateAsync(Path, content, Revision));

        Assert.Equal(content, _notes.Notes[Path].Content);
        Assert.Equal(Revision, saved.Revision);
        Assert.Equal(Path, saved.Path.Value);
    }

    [Fact]
    public async Task A_stale_revision_saves_nothing_and_explains_how_to_retry()
    {
        var result = await UpdateAsync(Path, Original.Replace("v1", "v2", StringComparison.Ordinal), "0000000000000000");

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains("`read_note`", failure.Message, StringComparison.Ordinal);
        Assert.Equal(Original, _notes.Notes[Path].Content);
    }

    [Fact]
    public async Task Keeps_the_created_date_the_type_and_the_project()
    {
        var content = Original
            .Replace("created: 2026-12-01", "created: 2026-12-08", StringComparison.Ordinal)
            .Replace("type: runbook", "type: note", StringComparison.Ordinal)
            .Replace("project: payments\n", "", StringComparison.Ordinal);

        var message = ResultAssert.Invalid(await UpdateAsync(Path, content, Revision));

        Assert.Contains("`created` must stay `2026-12-01`", message, StringComparison.Ordinal);
        Assert.Contains("`type` must stay `runbook`", message, StringComparison.Ordinal);
        Assert.Contains("`project` must stay `payments`", message, StringComparison.Ordinal);
        Assert.Equal(Original, _notes.Notes[Path].Content);
    }

    [Fact]
    public async Task Keeps_the_plan_of_a_spec()
    {
        const string SpecPath = "plans/migrate/specs/001-a.md";
        const string Spec = "---\ntitle: 001 A\ntype: spec\nplan: migrate\ncreated: 2026-12-01\n---\n\nv1\n";
        _notes.Add(SpecPath, Spec);

        var moved = ResultAssert.Invalid(await UpdateAsync(SpecPath, Spec.Replace("plan: migrate", "plan: other", StringComparison.Ordinal), _notes.Notes[SpecPath].Revision));
        var kept = ResultAssert.Success(await UpdateAsync(SpecPath, Spec.Replace("v1", "v2", StringComparison.Ordinal), _notes.Notes[SpecPath].Revision));

        Assert.Contains("`plan` must stay `migrate`, because the folder of the note depends on it.", moved, StringComparison.Ordinal);
        Assert.Equal(SpecPath, kept.Path.Value);
    }

    [Fact]
    public async Task Updates_a_plan_note_that_keeps_no_plan_field()
    {
        const string PlanPath = "plans/migrate/plan.md";
        const string Plan = "---\ntitle: Migrate\ntype: plan\ncreated: 2026-12-01\n---\n\nv1\n";
        _notes.Add(PlanPath, Plan);

        var renamed = Plan.Replace("title: Migrate", "title: Migrate to EF Core", StringComparison.Ordinal).Replace("v1", "v2", StringComparison.Ordinal);
        var saved = ResultAssert.Success(await UpdateAsync(PlanPath, renamed, _notes.Notes[PlanPath].Revision));
        var withPlan = ResultAssert.Invalid(await UpdateAsync(PlanPath, renamed.Replace("type: plan\n", "type: plan\nplan: migrate\n", StringComparison.Ordinal), _notes.Notes[PlanPath].Revision));

        Assert.Equal(PlanPath, saved.Path.Value);
        Assert.Equal(renamed, _notes.Notes[PlanPath].Content);
        Assert.Contains("`plan` is only for notes of type `spec`", withPlan, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_spec_cannot_drop_its_plan_by_changing_its_type()
    {
        const string SpecPath = "plans/migrate/specs/001-a.md";
        const string Spec = "---\ntitle: 001 A\ntype: spec\nplan: migrate\ncreated: 2026-12-01\n---\n\nv1\n";
        _notes.Add(SpecPath, Spec);

        var message = ResultAssert.Invalid(await UpdateAsync(SpecPath, Spec.Replace("type: spec\nplan: migrate\n", "type: note\n", StringComparison.Ordinal), _notes.Notes[SpecPath].Revision));

        Assert.Contains("`type` must stay `spec`", message, StringComparison.Ordinal);
        Assert.Contains("`plan` must stay `migrate`", message, StringComparison.Ordinal);
        Assert.Equal(Spec, _notes.Notes[SpecPath].Content);
    }

    [Fact]
    public async Task A_note_without_a_plan_cannot_gain_one()
    {
        var message = ResultAssert.Invalid(await UpdateAsync(Path, Original.Replace("type: runbook", "type: spec", StringComparison.Ordinal).Replace("project: payments\n", "project: payments\nplan: migrate\n", StringComparison.Ordinal), Revision));

        Assert.Contains("`plan` must stay empty", message, StringComparison.Ordinal);
        Assert.Equal(Original, _notes.Notes[Path].Content);
    }

    [Fact]
    public async Task Gives_front_matter_to_a_note_written_without_it()
    {
        _notes.Add("notes/draft.md", "Just text");
        var content = "---\ntitle: Draft\ntype: note\ncreated: 2026-12-08\n---\n\nJust text\n";

        ResultAssert.Success(await UpdateAsync("notes/draft.md", content, _notes.Notes["notes/draft.md"].Revision));

        Assert.Equal(content, _notes.Notes["notes/draft.md"].Content);
    }

    [Fact]
    public async Task Reports_every_problem_at_once()
    {
        var message = ResultAssert.Invalid(await UpdateAsync("../a.md", "no front matter", " "));

        Assert.Contains("`..`", message, StringComparison.Ordinal);
        Assert.Contains("`revision` is required", message, StringComparison.Ordinal);
        Assert.Contains("must start with front matter", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_note_points_to_save_note()
    {
        var result = await UpdateAsync("notes/missing.md", Original, "x");

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("`save_note`", failure.Message, StringComparison.Ordinal);
    }

    private Task<Result<Engrama.Core.Notes.SaveNote.SavedNote>> UpdateAsync(string path, string content, string revision) =>
        new UpdateNoteHandler(_notes, new KeywordRelatedNotes()).HandleAsync(new UpdateNoteCommand(path, content, revision), TestContext.Current.CancellationToken);
}
