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

    private static RewrittenBody Rewrite(string body, string? project = null) =>
        LinkRewriter.Rewrite(body, project, _catalog);

    private static LinkCandidate Candidate(string path, string title, string? project) =>
        new(ResultAssert.Success(NotePath.Parse(path)), title, project);
}
