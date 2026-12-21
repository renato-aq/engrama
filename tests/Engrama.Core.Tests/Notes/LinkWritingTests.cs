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
        _save = new SaveNoteHandler(_notes, new FixedTimeProvider(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero)));
        _update = new UpdateNoteHandler(_notes);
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
