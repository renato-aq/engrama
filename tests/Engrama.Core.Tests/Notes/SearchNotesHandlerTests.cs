using Engrama.Core.Notes.SearchNotes;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class SearchNotesHandlerTests
{
    private readonly InMemoryNoteRepository _notes = new();

    public SearchNotesHandlerTests()
    {
        _notes.Add("runbooks/rotating-certificates.md", Note("Rotação de certificados mTLS", "runbook", "[kubernetes, security]", "Renew the certificate with cert-manager, then restart the pods."));
        _notes.Add("incidents/api-outage.md", Note("API outage", "incident", "[kubernetes]", "The certificate expired at 03:00. Rotation was manual."));
        _notes.Add("studies/rag.md", Note("RAG chunking", "study", "[ai]", "Chunks of 512 tokens with overlap."));
        _notes.Add("inbox/idea.md", "Automate certificate rotation one day.");
    }

    [Fact]
    public async Task Notes_with_more_terms_come_first()
    {
        var results = ResultAssert.Success(await SearchAsync(new("how was the certificate rotation manual", null, null, null, null)));

        Assert.Equal("incidents/api-outage.md", results.Hits[0].Note.Path.Value);
        Assert.Equal(5, results.Hits[0].MatchedTerms);
        Assert.Equal(3, results.Total);
    }

    [Fact]
    public async Task The_title_weighs_more_than_the_body()
    {
        var notes = new InMemoryNoteRepository();
        notes.Add("notes/a.md", Note("Other", "note", "[]", "Kafka, kafka and kafka."));
        notes.Add("notes/b.md", Note("Kafka", "note", "[]", "Topics."));

        var results = ResultAssert.Success(await new SearchNotesHandler(notes).HandleAsync(new("kafka", null, null, null, null), TestContext.Current.CancellationToken));

        Assert.Equal(["notes/b.md", "notes/a.md"], results.Hits.Select(hit => hit.Note.Path.Value));
    }

    [Theory]
    [InlineData("new", 0)]
    [InlineData("cert", 3)]
    [InlineData("manager", 1)]
    public async Task Terms_match_the_start_of_words(string query, int expected)
    {
        Assert.Equal(expected, ResultAssert.Success(await SearchAsync(new(query, null, null, null, null))).Total);
    }

    [Fact]
    public async Task Ignores_case_and_accents()
    {
        var results = ResultAssert.Success(await SearchAsync(new("ROTACAO", null, null, null, null)));

        Assert.Equal("runbooks/rotating-certificates.md", results.Hits[0].Note.Path.Value);
    }

    [Fact]
    public async Task Returns_a_snippet_around_the_first_match()
    {
        var results = ResultAssert.Success(await SearchAsync(new("overlap", null, null, null, null)));

        Assert.Equal("Chunks of 512 tokens with overlap.", Assert.Single(results.Hits).Snippet);
    }

    [Fact]
    public async Task Shortens_long_snippets()
    {
        _notes.Add("notes/long.md", Note("Long", "note", "[]", new string('a', 500) + " needle " + new string('b', 500)));

        var snippet = Assert.Single(ResultAssert.Success(await SearchAsync(new("needle", null, null, null, null))).Hits).Snippet;

        Assert.StartsWith("…", snippet, StringComparison.Ordinal);
        Assert.EndsWith("…", snippet, StringComparison.Ordinal);
        Assert.Contains("needle", snippet, StringComparison.Ordinal);
        Assert.True(snippet.Length <= SearchNotesHandler.SnippetLength + 2);
    }

    [Fact]
    public async Task Filters_references_by_type()
    {
        _notes.Add("references/certificate-chain.md", Note("Certificate chain", "reference", "[]", "Which certificate signs which."));

        var results = ResultAssert.Success(await SearchAsync(new("certificate", "reference", null, null, null)));

        Assert.Equal("references/certificate-chain.md", Assert.Single(results.Hits).Note.Path.Value);
    }

    [Fact]
    public async Task Applies_filters()
    {
        var results = ResultAssert.Success(await SearchAsync(new("certificate", "incident", "kubernetes", null, null)));

        Assert.Equal("incidents/api-outage.md", Assert.Single(results.Hits).Note.Path.Value);
    }

    [Fact]
    public async Task The_plan_filter_returns_the_plan_and_its_specs()
    {
        _notes.Add("plans/rotation/plan.md", Note("Automate certificate rotation", "plan", "[]", "Certificates rotate by hand today."));
        _notes.Add("plans/rotation/specs/001-install.md", "---\ntitle: 001 Install cert-manager\ntype: spec\nplan: rotation\ncreated: 2026-12-08\n---\n\nInstall it for certificate renewal.\n");
        _notes.Add("plans/other/plan.md", Note("Other certificate plan", "plan", "[]", "Certificate."));

        var results = ResultAssert.Success(await SearchAsync(new("certificate", null, null, null, null, "rotation")));

        Assert.Equal(["plans/rotation/plan.md", "plans/rotation/specs/001-install.md"], results.Hits.Select(hit => hit.Note.Path.Value).Order(StringComparer.Ordinal));
    }

    // ADR-012, rule 16.
    [Fact]
    public async Task The_plan_filter_returns_the_plan_and_its_specs_of_a_project_in_a_group()
    {
        _notes.Add("projects/acme/billing/plans/rotation/plan.md", Note("Automate certificate rotation", "plan", "[]", "Certificates rotate by hand today."));
        _notes.Add("projects/acme/billing/plans/rotation/specs/001-install.md", "---\ntitle: 001 Install cert-manager\ntype: spec\nproject: billing\nplan: rotation\ncreated: 2026-12-08\n---\n\nInstall it for certificate renewal.\n");
        _notes.Add("projects/acme/billing/plans/other/plan.md", Note("Other certificate plan", "plan", "[]", "Certificate."));

        var results = ResultAssert.Success(await SearchAsync(new("certificate", null, null, null, null, "rotation")));

        Assert.Equal(
            ["projects/acme/billing/plans/rotation/plan.md", "projects/acme/billing/plans/rotation/specs/001-install.md"],
            results.Hits.Select(hit => hit.Note.Path.Value).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Limits_the_hits_but_counts_them_all()
    {
        var results = ResultAssert.Success(await SearchAsync(new("certificate", null, null, null, 1)));

        Assert.Single(results.Hits);
        Assert.Equal(3, results.Total);
    }

    [Theory]
    [InlineData("", "`query` is required")]
    [InlineData("a ? !", "`query` is required")]
    public async Task Refuses_queries_without_words(string query, string expected)
    {
        Assert.Contains(expected, ResultAssert.Invalid(await SearchAsync(new(query, null, null, null, null))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_invalid_filters_at_once()
    {
        var message = ResultAssert.Invalid(await SearchAsync(new("x y", "recipe", null, null, 51)));

        Assert.Contains("`type`", message, StringComparison.Ordinal);
        Assert.Contains("`limit`", message, StringComparison.Ordinal);
    }

    private static string Note(string title, string type, string tags, string body) =>
        $"---\ntitle: {title}\ntype: {type}\ntags: {tags}\ncreated: 2026-12-08\n---\n\n{body}\n";

    private Task<Result<SearchResults>> SearchAsync(SearchNotesQuery query) =>
        new SearchNotesHandler(_notes).HandleAsync(query, TestContext.Current.CancellationToken);
}
