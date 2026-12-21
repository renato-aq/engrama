using Engrama.Core.Notes;
using Engrama.Core.Notes.Links;
using Xunit;

namespace Engrama.Core.Tests.Notes.Links;

// ADR-008, rules 9 to 12.
public class LinkRewriterTests
{
    private static readonly LinkCatalog _catalog = new(
    [
        Candidate("projects/payments-gateway/overview.md", "Payments Gateway", "payments-gateway"),
        Candidate("runbooks/restoring-a-postgresql-backup.md", "Restoring a PostgreSQL backup", null),
        Candidate("projects/a/runbooks/deploy.md", "Deploy", "a"),
        Candidate("projects/b/runbooks/deploy.md", "Deploy", "b"),
        Candidate("notes/arrays.md", "Arrays [[x]] notes", null),
        Candidate("notes/brackets.md", "Brackets [x]", null),
    ]);

    // The catalog of the review of spec 003, for the cases it found.
    private static readonly LinkCatalog _review = new(
    [
        Candidate("runbooks/deploy.md", "Deploy", null),
        Candidate("runbooks/rollback.md", "Rollback", null),
        Candidate("notes/runbooks-old-deploy.md", "Runbooks: old deploy", null),
        Candidate("notes/a-or-b.md", "A | B", null),
        Candidate("projects/c/runbooks/deploy.md", "Deploy", "c"),
        Candidate("projects/c/adrs/deploy.md", "Deploy", "c"),
    ]);

    [Fact]
    public void Stores_a_title_link_by_path_with_the_title_as_shown_text()
    {
        var rewritten = Rewrite("See [[payments gateway]].");

        Assert.Equal("See [[projects/payments-gateway/overview|Payments Gateway]].", rewritten.Body);
        Assert.Equal([new RewrittenLink("[[payments gateway]]", "[[projects/payments-gateway/overview|Payments Gateway]]")], rewritten.Links.Rewritten);
    }

    [Fact]
    public void Keeps_the_shown_text_that_was_given_and_the_heading()
    {
        var rewritten = Rewrite("[[Restoring a PostgreSQL backup#Rollback|how to undo]]");

        Assert.Equal("[[runbooks/restoring-a-postgresql-backup#Rollback|how to undo]]", rewritten.Body);
    }

    [Fact]
    public void A_title_that_cannot_be_shown_is_replaced_by_the_typed_target()
    {
        Assert.Equal("[[notes/arrays|Arrays x notes]]", Rewrite("[[Arrays x notes]]").Body);
        Assert.Equal("[[notes/brackets|brackets x]]", Rewrite("[[brackets x]]").Body);
    }

    [Theory]
    [InlineData("[[runbooks/restoring-a-postgresql-backup.md]]", "[[runbooks/restoring-a-postgresql-backup|Restoring a PostgreSQL backup]]")]
    [InlineData("[[runbooks/restoring-a-postgresql-backup.md|backup]]", "[[runbooks/restoring-a-postgresql-backup|backup]]")]
    [InlineData("[[projects/a/runbooks/deploy]]", "[[projects/a/runbooks/deploy|Deploy]]")]
    public void A_link_written_by_path_is_stored_in_the_same_form(string written, string stored)
    {
        Assert.Equal(stored, Rewrite(written).Body);
    }

    [Fact]
    public void A_stored_link_is_left_as_it_is_and_not_reported()
    {
        const string Body = "[[projects/payments-gateway/overview|the gateway]] and [[runbooks/restoring-a-postgresql-backup#Rollback|Restoring a PostgreSQL backup]]";

        var rewritten = Rewrite(Body);

        Assert.Equal(Body, rewritten.Body);
        Assert.True(rewritten.Links.IsEmpty);
    }

    [Fact]
    public void Rewriting_is_idempotent()
    {
        const string Body = "[[Payments Gateway]], [[Deploy]], [[Missing]], [[Arrays x notes]], [[Restoring a PostgreSQL backup#Rollback]] and `[[Deploy]]`.";

        var once = Rewrite(Body, "a").Body;

        Assert.Equal(once, Rewrite(once, "a").Body);
        Assert.Equal(once, Rewrite(once, "b").Body);
    }

    [Fact]
    public void Unresolved_and_ambiguous_links_are_kept_as_written_and_reported_once()
    {
        var rewritten = Rewrite("[[Missing note]], [[Deploy#Steps]], [[Missing note]] and [[Deploy#Steps]].", project: "engrama");

        Assert.Equal("[[Missing note]], [[Deploy#Steps]], [[Missing note]] and [[Deploy#Steps]].", rewritten.Body);
        Assert.Equal(["[[Missing note]]"], rewritten.Links.Unresolved);
        var ambiguous = Assert.Single(rewritten.Links.Ambiguous);
        Assert.Equal("[[Deploy#Steps]]", ambiguous.Written);
        Assert.Equal(["projects/a/runbooks/deploy.md", "projects/b/runbooks/deploy.md"], ambiguous.Candidates.Select(path => path.Value));
        Assert.Equal(["[[projects/a/runbooks/deploy#Steps|Deploy]]", "[[projects/b/runbooks/deploy#Steps|Deploy]]"], ambiguous.Choices);
    }

    [Fact]
    public void A_repeated_title_resolves_in_the_project_of_the_note()
    {
        Assert.Equal("[[projects/b/runbooks/deploy|Deploy]]", Rewrite("[[Deploy]]", project: "b").Body);
    }

    [Fact]
    public void Only_the_links_change()
    {
        const string Body = "# Not a title\r\n\r\n```\n[[Payments Gateway]]\n```\n- `[[Payments Gateway]]` is the syntax\n\n![[Payments Gateway]]  \n";

        var rewritten = Rewrite(Body);

        Assert.Equal(Body.Replace("![[Payments Gateway]]", "![[projects/payments-gateway/overview|Payments Gateway]]", StringComparison.Ordinal), rewritten.Body);
        Assert.Single(rewritten.Links.Rewritten);
    }

    [Fact]
    public void A_body_without_links_is_unchanged_and_reports_nothing()
    {
        var rewritten = Rewrite("Plain text with [brackets] and [[ ]].");

        Assert.Equal("Plain text with [brackets] and [[ ]].", rewritten.Body);
        Assert.True(rewritten.Links.IsEmpty);
    }

    // Finding 1: a link in a table is stored with `\|`, and `\|` is understood everywhere.
    [Theory]
    [InlineData("| Step | Note |\n|---|---|\n| 1 | [[Deploy]] |", "| Step | Note |\n|---|---|\n| 1 | [[runbooks/deploy\\|Deploy]] |")]
    [InlineData("| 1 | [[Deploy\\|the deploy]] |", "| 1 | [[runbooks/deploy\\|the deploy]] |")]
    [InlineData("| 1 | [[runbooks/deploy|Deploy]] |", "| 1 | [[runbooks/deploy\\|Deploy]] |")]
    [InlineData("See [[Deploy\\|the deploy]].", "See [[runbooks/deploy\\|the deploy]].")]
    [InlineData("| 1 | [[A B]] |", "| 1 | [[notes/a-or-b\\|A B]] |")]
    [InlineData("> | a | b |\n> |---|---|\n> | 1 | [[Deploy]] |", "> | a | b |\n> |---|---|\n> | 1 | [[runbooks/deploy\\|Deploy]] |")]
    [InlineData("> | x | [[A B\\|]] |", "> | x | [[notes/a-or-b\\|A B]] |")]
    [InlineData("See [[A B\\|]].", "See [[notes/a-or-b\\|A B]].")]
    public void Links_in_tables_are_stored_with_an_escaped_pipe(string body, string expected)
    {
        var once = Review(body).Body;

        Assert.Equal(expected, once);
        Assert.Equal(once, Review(once).Body);
    }

    [Fact]
    public void A_link_stored_for_a_table_is_left_as_it_is_and_not_reported()
    {
        var rewritten = Review("| 1 | [[runbooks/deploy\\|Deploy]] |");

        Assert.Equal("| 1 | [[runbooks/deploy\\|Deploy]] |", rewritten.Body);
        Assert.True(rewritten.Links.IsEmpty);
    }

    [Fact]
    public void An_ambiguous_link_in_a_table_offers_choices_for_a_table()
    {
        var ambiguous = Assert.Single(Review("| [[Deploy]] |", "c").Links.Ambiguous);

        Assert.All(ambiguous.Choices, choice => Assert.Contains("\\|Deploy]]", choice, StringComparison.Ordinal));
    }

    // Finding 3: a link inside the note is left alone.
    [Theory]
    [InlineData("See [[#Rollback]] below.")]
    [InlineData("See [[#^block|that block]].")]
    public void A_link_to_a_heading_of_the_same_note_is_left_as_written_and_not_reported(string body)
    {
        var rewritten = Review(body);

        Assert.Equal(body, rewritten.Body);
        Assert.True(rewritten.Links.IsEmpty);
    }

    // Finding 6: a stored link whose note is gone keeps pointing nowhere.
    [Fact]
    public void A_stored_link_whose_note_is_gone_is_kept_and_reported_unresolved()
    {
        var rewritten = Review("[[runbooks/old-deploy|Old deploy]]");

        Assert.Equal("[[runbooks/old-deploy|Old deploy]]", rewritten.Body);
        Assert.Equal(["[[runbooks/old-deploy|Old deploy]]"], rewritten.Links.Unresolved);
    }

    // Finding 9: embeds of notes keep their `!`, attachments and non-links are untouched.
    [Fact]
    public void An_embed_of_a_note_is_resolved_and_keeps_its_exclamation_mark_in_the_report()
    {
        var rewritten = Review("![[Deploy]] ![[diagram.png]] \\[[Deploy]] [[Deploy]](https://example.com) [[1]](https://x)");

        Assert.Equal("![[runbooks/deploy|Deploy]] ![[diagram.png]] \\[[Deploy]] [[Deploy]](https://example.com) [[1]](https://x)", rewritten.Body);
        Assert.Equal([new RewrittenLink("![[Deploy]]", "![[runbooks/deploy|Deploy]]")], rewritten.Links.Rewritten);
        Assert.Empty(rewritten.Links.Unresolved);
    }

    [Fact]
    public void An_unresolved_embed_is_reported_with_its_exclamation_mark()
    {
        Assert.Equal(["![[Missing diagram]]"], Review("![[Missing diagram]]").Links.Unresolved);
    }

    // Finding 8: a note waits for a new one only when writing it again would point to it.
    [Fact]
    public void A_body_awaits_a_note_only_when_a_link_would_now_be_rewritten_to_it()
    {
        var catalog = new LinkCatalog(
        [
            Candidate("studies/c-tips.md", "C# tips", null),
            Candidate("notes/c.md", "C", null),
            Candidate("runbooks/deploy.md", "Deploy", null),
        ]);
        var c = ResultAssert.Success(NotePath.Parse("notes/c.md"));
        var deploy = ResultAssert.Success(NotePath.Parse("runbooks/deploy.md"));

        Assert.False(LinkRewriter.AwaitsNote("[[C# tips]]", null, c, catalog));
        Assert.True(LinkRewriter.AwaitsNote("[[C#Usage]]", null, c, catalog));
        Assert.True(LinkRewriter.AwaitsNote("[[deploy]]", null, deploy, catalog));
        Assert.False(LinkRewriter.AwaitsNote("[[runbooks/deploy|Deploy]]", null, deploy, catalog));
        Assert.False(LinkRewriter.AwaitsNote("`[[deploy]]` and [[#Deploy]]", null, deploy, catalog));
    }

    private static RewrittenBody Review(string body, string? project = null) =>
        LinkRewriter.Rewrite(body, project, _review);

    private static RewrittenBody Rewrite(string body, string? project = null) =>
        LinkRewriter.Rewrite(body, project, _catalog);

    private static LinkCandidate Candidate(string path, string title, string? project) =>
        new(ResultAssert.Success(NotePath.Parse(path)), title, project);
}
