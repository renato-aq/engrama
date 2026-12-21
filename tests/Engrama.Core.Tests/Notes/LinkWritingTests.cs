using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Notes.UpdateNote;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

// ADR-008, rules 13 to 15: save_note and update_note store links by path and report them.
public class LinkWritingTests
{
    private readonly InMemoryNoteRepository _notes = new();
    private readonly SaveNoteHandler _save;
    private readonly UpdateNoteHandler _update;

    public LinkWritingTests()
    {
        _save = new SaveNoteHandler(_notes, new FixedTimeProvider(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero)), new KeywordRelatedNotes());
        _update = new UpdateNoteHandler(_notes, new KeywordRelatedNotes());
        _notes.Add("projects/payments-gateway/overview.md", Note("Payments Gateway", "project", "payments-gateway", "Card payments."));
        _notes.Add("runbooks/deploy.md", Note("Deploy", "runbook", null, "Steps."));
        _notes.Add("projects/a/runbooks/backup.md", Note("Backup", "runbook", "a", "Steps."));
        _notes.Add("projects/b/runbooks/backup.md", Note("Backup", "runbook", "b", "Steps."));
    }

    [Fact]
    public async Task Saving_stores_links_by_path_and_returns_the_revision_of_the_stored_text()
    {
        var saved = await SaveAsync("Card refunds", "See [[payments gateway]], [[Backup]] and [[Missing note]].");

        var stored = _notes.Notes[saved.Path.Value];
        Assert.EndsWith(
            "See [[projects/payments-gateway/overview|Payments Gateway]], [[Backup]] and [[Missing note]].\n",
            stored.Content,
            StringComparison.Ordinal);
        Assert.Equal(stored.Revision, saved.Revision);
        Assert.Equal("[[projects/payments-gateway/overview|Payments Gateway]]", Assert.Single(saved.Links.Rewritten).Stored);
        Assert.Equal(["[[Missing note]]"], saved.Links.Unresolved);
        Assert.Equal("[[Backup]]", Assert.Single(saved.Links.Ambiguous).Written);
    }

    [Fact]
    public async Task A_note_can_link_to_itself_when_it_is_saved()
    {
        var saved = await SaveAsync("Card refunds", "Back to [[Card refunds#Top]].");

        Assert.EndsWith("Back to [[notes/card-refunds#Top|Card refunds]].\n", _notes.Notes[saved.Path.Value].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_note_without_links_reports_nothing()
    {
        var saved = await SaveAsync("Card refunds", "No links.");

        Assert.True(saved.Links.IsEmpty);
        Assert.Empty(saved.Waiting);
    }

    [Fact]
    public async Task Saving_lists_the_notes_that_were_waiting_for_its_title()
    {
        _notes.Add("plans/migrate/plan.md", Note("Migrate", "plan", null, "1. [[001 Create the DbContext]]\n2. [[002 Map the tables]]"));
        _notes.Add("inbox/todo.md", "Hand-written: [[001 create the dbcontext#Steps|first]]");
        _notes.Add("notes/code.md", Note("Code", "note", null, "`[[001 Create the DbContext]]`"));

        var saved = await SaveAsync("001 Create the DbContext", "## Goal", type: "spec", plan: "migrate");

        Assert.Equal(["inbox/todo.md", "plans/migrate/plan.md"], saved.Waiting.Select(path => path.Value));
    }

    [Fact]
    public async Task A_link_in_invalid_front_matter_is_not_waiting()
    {
        _notes.Add("notes/bad.md", "---\ntitle: Bad\nrelated: \"[[Card refunds]]\"\n---\n\nNo link.\n");
        _notes.Add("notes/bad-body.md", "---\ntitle: Bad\n---\n\n[[Card refunds]]\n");

        var saved = await SaveAsync("Card refunds", "x");

        Assert.Equal(["notes/bad-body.md"], saved.Waiting.Select(path => path.Value));
    }

    [Fact]
    public async Task A_note_that_links_to_the_new_one_by_path_is_not_waiting()
    {
        _notes.Add("notes/a.md", Note("A", "note", null, "[[runbooks/deploy|Deploy]]"));

        Assert.Empty((await SaveAsync("Deploy steps", "x")).Waiting);
    }

    [Fact]
    public async Task Updating_rewrites_only_the_body_and_keeps_the_front_matter_byte_for_byte()
    {
        const string FrontMatter = "---\r\ntitle:   'Card refunds'\r\ntype: note\r\ncreated: 2026-12-01\r\naliases: [refunds]   # mine\r\n---\r\n";
        _notes.Add("notes/card-refunds.md", FrontMatter + "\r\nOld.\r\n");

        var updated = await UpdateAsync("notes/card-refunds.md", FrontMatter + "\r\nSee [[Payments Gateway]] and [[Deploy]].\r\n");

        Assert.Equal(
            FrontMatter + "\r\nSee [[projects/payments-gateway/overview|Payments Gateway]] and [[runbooks/deploy|Deploy]].\r\n",
            _notes.Notes["notes/card-refunds.md"].Content);
        Assert.Equal(_notes.Notes["notes/card-refunds.md"].Revision, updated.Revision);
        Assert.Equal(2, updated.Links.Rewritten.Count);
    }

    [Fact]
    public async Task Writing_the_stored_text_again_changes_nothing()
    {
        var saved = await SaveAsync("Card refunds", "See [[Payments Gateway]], [[Backup]] and [[Missing note]].");
        var stored = _notes.Notes[saved.Path.Value].Content;

        var again = await UpdateAsync(saved.Path.Value, stored);

        Assert.Equal(stored, _notes.Notes[saved.Path.Value].Content);
        Assert.Equal(saved.Revision, again.Revision);
        Assert.Empty(again.Links.Rewritten);
    }

    [Fact]
    public async Task A_renamed_target_keeps_the_links_to_it()
    {
        var linking = await SaveAsync("Card refunds", "See [[Deploy]].");
        var deploy = _notes.Notes["runbooks/deploy.md"].Content;
        await UpdateAsync("runbooks/deploy.md", deploy.Replace("title: \"Deploy\"", "title: \"Deploying to production\"", StringComparison.Ordinal));

        var again = await UpdateAsync(linking.Path.Value, _notes.Notes[linking.Path.Value].Content);

        Assert.Contains("title: \"Deploying to production\"", _notes.Notes["runbooks/deploy.md"].Content, StringComparison.Ordinal);
        Assert.EndsWith("See [[runbooks/deploy|Deploy]].\n", _notes.Notes[linking.Path.Value].Content, StringComparison.Ordinal);
        Assert.True(again.Links.IsEmpty);
    }

    [Fact]
    public async Task A_note_moved_by_hand_leaves_its_links_unresolved()
    {
        var linking = await SaveAsync("Card refunds", "See [[Deploy]].");
        _notes.Add("runbooks/deploying.md", _notes.Notes["runbooks/deploy.md"].Content);
        _notes.Remove("runbooks/deploy.md");

        var again = await UpdateAsync(linking.Path.Value, _notes.Notes[linking.Path.Value].Content);

        Assert.Equal(["[[runbooks/deploy|Deploy]]"], again.Links.Unresolved);
    }

    [Fact]
    public async Task Updating_the_title_lists_the_notes_that_were_waiting_for_the_new_one()
    {
        _notes.Add("notes/a.md", Note("A", "note", null, "[[Deploying to production]]"));
        var deploy = _notes.Notes["runbooks/deploy.md"].Content;

        var renamed = await UpdateAsync("runbooks/deploy.md", deploy.Replace("title: \"Deploy\"", "title: \"Deploying to production\"", StringComparison.Ordinal));
        var unchanged = await UpdateAsync("runbooks/deploy.md", _notes.Notes["runbooks/deploy.md"].Content.Replace("Steps.", "More steps.", StringComparison.Ordinal));

        Assert.Equal(["notes/a.md"], renamed.Waiting.Select(path => path.Value));
        Assert.Empty(unchanged.Waiting);
    }

    [Fact]
    public async Task Updating_a_note_without_front_matter_reads_its_links_too()
    {
        _notes.Add("inbox/idea.md", "Just text");

        var updated = await UpdateAsync("inbox/idea.md", Note("Idea", "note", null, "[[Deploy]]"));

        Assert.EndsWith("[[runbooks/deploy|Deploy]]\n", _notes.Notes["inbox/idea.md"].Content, StringComparison.Ordinal);
        Assert.Single(updated.Links.Rewritten);
    }

    // Finding 4: the limit holds for the stored body, so a note can always be written again with its own text.
    [Fact]
    public async Task Saving_refuses_a_body_that_its_stored_links_push_over_the_limit()
    {
        var body = string.Concat(Enumerable.Repeat("[[Payments Gateway]]\n", SaveNoteHandler.MaxBodyLength / 21));

        var message = ResultAssert.Invalid(await _save.HandleAsync(new("Long", "note", body, null, null), TestContext.Current.CancellationToken));

        Assert.Contains("once its links are stored by path, which add", message, StringComparison.Ordinal);
        Assert.Contains($"The maximum is {SaveNoteHandler.MaxBodyLength}.", message, StringComparison.Ordinal);
        Assert.DoesNotContain("notes/long.md", _notes.Notes.Keys);
    }

    [Fact]
    public async Task Updating_refuses_a_body_that_its_stored_links_push_over_the_limit()
    {
        _notes.Add("notes/long.md", Note("Long", "note", null, "x"));
        var body = string.Concat(Enumerable.Repeat("[[Payments Gateway]]\n", SaveNoteHandler.MaxBodyLength / 21));

        var result = await _update.HandleAsync(new("notes/long.md", Note("Long", "note", null, body), _notes.Notes["notes/long.md"].Revision), TestContext.Current.CancellationToken);

        Assert.Contains("The body has", ResultAssert.Invalid(result), StringComparison.Ordinal);
        Assert.Contains("which add", ResultAssert.Invalid(result), StringComparison.Ordinal);
        Assert.EndsWith("\n\nx\n", _notes.Notes["notes/long.md"].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stored_body_at_the_limit_can_be_written_again()
    {
        var filler = new string('a', SaveNoteHandler.MaxBodyLength - 200);
        var saved = await SaveAsync("Long", filler + " [[Payments Gateway]]");
        var stored = _notes.Notes[saved.Path.Value].Content;

        var again = await UpdateAsync(saved.Path.Value, stored);

        Assert.Equal(saved.Revision, again.Revision);
    }

    // Finding 7: a bare carriage return in the front matter no longer throws.
    [Theory]
    [InlineData("---\ntitle: Card refunds\ntype: note\ncreated: 2026-12-01\r---\nSee [[Deploy]].")]
    [InlineData("---\rtitle: Card refunds\rtype: note\rcreated: 2026-12-01\r---\rSee [[Deploy]].")]
    public async Task Updating_a_note_with_bare_carriage_returns_rewrites_its_body(string content)
    {
        _notes.Add("notes/card-refunds.md", "old");

        await UpdateAsync("notes/card-refunds.md", content);

        Assert.Equal(content.Replace("[[Deploy]]", "[[runbooks/deploy|Deploy]]", StringComparison.Ordinal), _notes.Notes["notes/card-refunds.md"].Content);
    }

    // Finding 8: listed only when the link now resolves to the new note.
    [Fact]
    public async Task A_note_whose_link_resolves_elsewhere_is_not_waiting()
    {
        _notes.Add("studies/c-tips.md", Note("C# tips", "study", null, "x"));
        _notes.Add("notes/tips.md", Note("Tips", "note", null, "[[C# tips]]"));
        _notes.Add("notes/deploy-ref.md", Note("Deploy ref", "note", null, "Hand-written [[Deploy]]"));

        var c = await SaveAsync("C", "x");
        var deploy = await SaveAsync("Deploy", "x", type: "reference");

        Assert.Empty(c.Waiting);
        Assert.Empty(deploy.Waiting);
    }

    [Fact]
    public async Task A_note_in_another_project_waits_with_its_own_project()
    {
        _notes.Add("projects/a/overview.md", Note("A", "project", "a", "x"));
        _notes.Add("projects/a/notes/todo.md", Note("Todo", "note", "a", "[[Card refunds]]"));
        _notes.Add("notes/general.md", Note("General", "note", null, "[[Card refunds]]"));

        var inProject = await SaveAsync("Card refunds", "x", project: "a");

        Assert.Equal(["notes/general.md", "projects/a/notes/todo.md"], inProject.Waiting.Select(path => path.Value));
    }

    private async Task<SavedNote> SaveAsync(string title, string body, string type = "note", string? project = null, string? plan = null)
    {
        if (plan is not null && !_notes.Notes.ContainsKey($"plans/{plan}/plan.md"))
        {
            _notes.Add($"plans/{plan}/plan.md", Note(plan, "plan", null, "x"));
        }

        return ResultAssert.Success(await _save.HandleAsync(new(title, type, body, null, project, plan), TestContext.Current.CancellationToken));
    }

    private async Task<SavedNote> UpdateAsync(string path, string content) =>
        ResultAssert.Success(await _update.HandleAsync(new(path, content, _notes.Notes[path].Revision), TestContext.Current.CancellationToken));

    private static string Note(string title, string type, string? project, string body) =>
        $"---\ntitle: \"{title}\"\ntype: {type}\n{(project is null ? "" : $"project: {project}\n")}created: 2026-12-01\n---\n\n{body}\n";
}
