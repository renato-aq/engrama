using Engrama.Core.Notes;
using Engrama.Core.Notes.Links;
using Xunit;

namespace Engrama.Core.Tests.Notes.Links;

// ADR-008, rules 5 to 8.
public class LinkResolutionTests
{
    private static readonly LinkCatalog _catalog = new(
    [
        Candidate("runbooks/restoring-a-postgresql-backup.md", "Restoring a PostgreSQL backup", null),
        Candidate("runbooks/deploy.md", "Deploy", null),
        Candidate("projects/payments/runbooks/deploy.md", "Deploy", "payments"),
        Candidate("projects/billing/runbooks/deploy.md", "Deploy", "billing"),
        Candidate("projects/billing/adrs/deploy.md", "Deploy", "billing"),
        Candidate("projects/payments/overview.md", "Payments Gateway", "payments"),
        Candidate("snippets/c-tips.md", "C# tips", null),
        Candidate("inbox/idea.md", "idea", null),
        Candidate("notes/runbooks-deploy.md", "runbooks/deploy", null),
    ]);

    [Theory]
    [InlineData("runbooks/deploy")]
    [InlineData("runbooks/deploy.md")]
    [InlineData("projects/payments/runbooks/deploy")]
    public void A_path_wins_with_or_without_the_extension(string target)
    {
        var resolution = Resolve(target, project: "billing");

        Assert.Equal(LinkOutcome.Resolved, resolution.Outcome);
        Assert.True(resolution.ByPath);
        Assert.Equal(target.EndsWith(".md", StringComparison.Ordinal) ? target : target + ".md", resolution.Target!.Path.Value);
    }

    [Fact]
    public void A_path_keeps_its_heading()
    {
        var resolution = Resolve("runbooks/deploy#Rollback");

        Assert.Equal("runbooks/deploy.md", resolution.Target!.Path.Value);
        Assert.Equal("Rollback", resolution.Heading);
    }

    [Fact]
    public void A_title_that_is_also_a_path_is_read_as_the_path()
    {
        Assert.Equal("runbooks/deploy.md", Resolve("runbooks/deploy").Target!.Path.Value);
    }

    // Read as a title, such a target finds the note titled "runbooks/deploy" or nothing, never a file by path.
    [Theory]
    [InlineData("../runbooks/deploy", "notes/runbooks-deploy.md")]
    [InlineData("/runbooks/deploy", "notes/runbooks-deploy.md")]
    [InlineData("runbooks\\deploy", "notes/runbooks-deploy.md")]
    [InlineData(".git/config", null)]
    [InlineData("C:/runbooks/deploy", null)]
    public void A_target_that_would_leave_the_knowledge_base_is_read_as_a_title(string target, string? expected)
    {
        var resolution = Resolve(target);

        Assert.False(resolution.ByPath);
        Assert.Equal(expected, resolution.Target?.Path.Value);
    }

    [Fact]
    public void A_path_of_no_note_is_read_as_a_title()
    {
        var resolution = Resolve("runbooks/restoring a postgresql backup");

        Assert.False(resolution.ByPath);
        Assert.Equal(LinkOutcome.Unresolved, resolution.Outcome);
    }

    [Fact]
    public void A_title_is_found_by_its_key()
    {
        var resolution = Resolve("restoring a postgresql backup!");

        Assert.Equal(LinkOutcome.Resolved, resolution.Outcome);
        Assert.False(resolution.ByPath);
        Assert.Equal("runbooks/restoring-a-postgresql-backup.md", resolution.Target!.Path.Value);
    }

    [Fact]
    public void A_title_keeps_its_heading()
    {
        var resolution = Resolve("Restoring a PostgreSQL backup # Rollback");

        Assert.Equal("runbooks/restoring-a-postgresql-backup.md", resolution.Target!.Path.Value);
        Assert.Equal("Rollback", resolution.Heading);
    }

    [Fact]
    public void A_hash_that_is_part_of_the_title_is_not_a_heading()
    {
        var whole = Resolve("C# tips");
        var withHeading = Resolve("C# tips#Usage");

        Assert.Equal("snippets/c-tips.md", whole.Target!.Path.Value);
        Assert.Null(whole.Heading);
        Assert.Equal("snippets/c-tips.md", withHeading.Target!.Path.Value);
        Assert.Equal("Usage", withHeading.Heading);
    }

    [Fact]
    public void A_note_without_front_matter_is_found_by_its_file_name()
    {
        Assert.Equal("inbox/idea.md", Resolve("Idea").Target!.Path.Value);
    }

    [Theory]
    [InlineData("payments", "projects/payments/runbooks/deploy.md")]
    [InlineData(null, "runbooks/deploy.md")]
    public void Between_repeated_titles_the_same_project_wins(string? project, string expected)
    {
        var resolution = Resolve("Deploy", project);

        Assert.Equal(LinkOutcome.Resolved, resolution.Outcome);
        Assert.Equal(expected, resolution.Target!.Path.Value);
    }

    [Fact]
    public void A_tie_in_the_same_project_is_ambiguous_among_those_notes()
    {
        var resolution = Resolve("Deploy#Steps", "billing");

        Assert.Equal(LinkOutcome.Ambiguous, resolution.Outcome);
        Assert.Equal(["projects/billing/adrs/deploy.md", "projects/billing/runbooks/deploy.md"], resolution.Candidates.Select(candidate => candidate.Path.Value));
        Assert.Equal("Steps", resolution.Heading);
    }

    [Fact]
    public void A_tie_with_no_note_in_the_same_project_is_ambiguous_among_all()
    {
        var resolution = Resolve("Deploy", "engrama");

        Assert.Equal(LinkOutcome.Ambiguous, resolution.Outcome);
        Assert.Equal(4, resolution.Candidates.Count);
    }

    [Theory]
    [InlineData("Missing note")]
    [InlineData("!!!")]
    [InlineData("#Heading")]
    public void Nothing_to_point_to_is_unresolved(string target)
    {
        Assert.Equal(LinkOutcome.Unresolved, Resolve(target).Outcome);
    }

    [Fact]
    public void An_empty_key_matches_no_title_with_an_empty_key()
    {
        var catalog = new LinkCatalog([Candidate("notes/a.md", "!!!", null)]);

        Assert.Equal(LinkOutcome.Unresolved, LinkResolution.Of(Link("???"), null, catalog).Outcome);
    }

    [Fact]
    public void A_link_awaits_a_title_only_when_it_is_not_by_path()
    {
        Assert.True(LinkResolution.Awaits(Link("Missing note#Steps"), "missing note", _catalog));
        Assert.True(LinkResolution.Awaits(Link("deploy"), "deploy", _catalog));
        Assert.False(LinkResolution.Awaits(Link("runbooks/deploy"), "runbooks deploy", _catalog));
        Assert.False(LinkResolution.Awaits(Link("Missing note"), "", _catalog));
    }

    private static LinkResolution Resolve(string target, string? project = null) =>
        LinkResolution.Of(Link(target), project, _catalog);

    private static WikiLink Link(string target) => Assert.Single(WikiLink.Extract($"[[{target}]]"));

    private static LinkCandidate Candidate(string path, string title, string? project) =>
        new(ResultAssert.Success(NotePath.Parse(path)), title, project);
}
