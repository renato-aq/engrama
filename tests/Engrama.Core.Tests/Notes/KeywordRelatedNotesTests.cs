using Engrama.Core.Notes;
using Engrama.Core.Notes.Related;
using Xunit;

namespace Engrama.Core.Tests.Notes;

// Spec 005: the keyword similarity behind the related notes port.
public class KeywordRelatedNotesTests
{
    private static readonly NotePath _self = ResultAssert.Success(NotePath.Parse("notes/new.md"));

    [Fact]
    public async Task A_note_that_shares_title_words_is_related()
    {
        var related = await FindAsync("Rotating mTLS certificates", [Note("runbooks/certs.md", "mTLS certificates of the gateway"), Note("studies/rag.md", "RAG chunking")]);

        Assert.Equal(["runbooks/certs.md"], Paths(related));
    }

    // Terms match the start of words, as in search: there is no stemming until a semantic similarity.
    [Fact]
    public async Task Different_forms_of_a_word_do_not_match()
    {
        Assert.Empty(await FindAsync("Rotating certificates", [Note("runbooks/certs.md", "Certificate rotation")]));
    }

    [Fact]
    public async Task Tags_count_on_both_sides()
    {
        var related = await FindAsync(
            "Ingress controller",
            [Note("runbooks/upgrade.md", "Upgrading the cluster", tags: "[kubernetes, ingress]"), Note("notes/kubernetes.md", "Kubernetes notes")],
            tags: ["kubernetes"]);

        Assert.Equal(["runbooks/upgrade.md", "notes/kubernetes.md"], Paths(related));
    }

    [Fact]
    public async Task Unrelated_notes_give_nothing()
    {
        Assert.Empty(await FindAsync("Rotating mTLS certificates", [Note("studies/rag.md", "RAG chunking strategies"), Note("meetings/sync.md", "Weekly sync")]));
    }

    [Theory]
    [InlineData("Migração para o EF Core", "Guia para o Angular")]
    [InlineData("History of the payments project", "Rotation of the certificates")]
    [InlineData("Use PostgreSQL for the ledger", "Use Polly for HTTP retries")]
    [InlineData("Usar o Redis como cache", "Uso do Kafka")]
    public async Task Common_words_are_never_shared(string title, string other)
    {
        Assert.Empty(await FindAsync(title, [Note("notes/other.md", other)]));
    }

    // Review finding 2: one shared word is enough only when it is rare in the base.
    [Fact]
    public async Task One_shared_word_that_is_common_in_the_base_is_not_enough()
    {
        var related = await FindAsync(
            "Kubernetes ingress",
            [
                Note("notes/upgrade.md", "Kubernetes upgrade"),
                Note("notes/a.md", "Kubernetes policies"),
                Note("notes/b.md", "Kubernetes on a laptop"),
                Note("notes/c.md", "Helm charts", tags: "[kubernetes]"),
                .. Fillers(6),
            ]);

        Assert.Empty(related);
    }

    [Theory]
    [InlineData("Rotating mTLS certificates", "[mtls, certificates, security]", "Rotação de certificados mTLS", "[mtls, certificados, seguranca]")]
    [InlineData("Rotação de certificados mTLS", "[mtls, certificados, seguranca]", "Rotating mTLS certificates", "[mtls, certificates, security]")]
    [InlineData("Embeddings and vector search", "[rag]", "RAG chunking strategies", "[]")]
    [InlineData("Team offsite ideas", "[]", "Ideias para o offsite do time", "[]")]
    [InlineData("Docker compose for PostgreSQL", "[docker]", "Use PostgreSQL for the payments ledger", "[]")]
    [InlineData("The new API for the ledger", "[]", "Ledger entities", "[]")]
    public async Task One_rare_word_in_the_titles_or_tags_of_both_notes_is_enough(string title, string tags, string other, string otherTags)
    {
        var related = await FindAsync(title, [Note("notes/other.md", other, tags: otherTags), .. Fillers(20)], tags: Tags(tags));

        Assert.Equal(["notes/other.md"], Paths(related));
    }

    [Fact]
    public async Task A_rare_word_shared_only_in_a_body_or_a_path_is_not_enough()
    {
        var related = await FindAsync(
            "Rotating mTLS certificates",
            [Note("notes/body.md", "API outage", body: "The mTLS handshake failed."), Note("mtls/notes/path.md", "Gateway setup"), .. Fillers(5)]);

        Assert.Empty(related);
    }

    [Fact]
    public async Task A_word_rare_by_share_counts_in_a_large_base()
    {
        // 40 other notes: a tenth is 4, so a word in the titles of four notes is still rare.
        IEnumerable<ScannedNote> kafka = [.. Enumerable.Range(0, 4).Select(index => Note($"notes/kafka-{index}.md", $"Kafka topic {index}"))];

        var related = await FindAsync("Kafka consumers", [.. kafka, .. Fillers(36)]);

        Assert.Equal(4, related.Count);
    }

    // Review finding 1: the example title of the adr type.
    [Fact]
    public async Task Use_and_a_template_heading_do_not_make_notes_related()
    {
        var related = await FindAsync(
            "Use PostgreSQL for the payments ledger",
            [
                Note("projects/payments-gateway/adrs/use-polly-for-http-retries.md", "Use Polly for HTTP retries", project: "payments-gateway"),
                Note("runbooks/restoring-a-backup.md", "Restoring a backup", body: "## When to use\n\nWhen PostgreSQL fails."),
                Note("runbooks/restoring-a-postgresql-backup.md", "Restoring a PostgreSQL backup", body: "## When to use\n\nSteps."),
                .. Fillers(10),
            ]);

        Assert.Equal(["runbooks/restoring-a-postgresql-backup.md"], Paths(related));
    }

    // Review finding 3: short terms match whole words only.
    [Fact]
    public async Task A_term_shorter_than_four_letters_matches_only_whole_words()
    {
        var related = await FindAsync(
            "CI pipeline",
            [Note("notes/circuit.md", "Circuit breakers"), Note("notes/ci-runners.md", "CI runners"), Note("notes/body.md", "Outage", body: "The circuit breaker opened."), .. Fillers(5)],
            tags: ["ci"]);

        Assert.Equal(["notes/ci-runners.md"], Paths(related));
    }

    [Fact]
    public async Task Numbers_such_as_spec_numbers_and_dates_do_not_count()
    {
        Assert.Empty(await FindAsync("001 Map the tables", [Note("plans/b/specs/001-create-the-login-page.md", "001 Create the login page")]));
        Assert.Empty(await FindAsync("Sync 2026-12-08", [Note("notes/outage.md", "Outage on 2026-12-08")]));
    }

    [Fact]
    public async Task A_query_of_one_word_needs_that_word_in_a_title_or_tags()
    {
        var related = await FindAsync(
            "Kubernetes",
            [Note("notes/k8s.md", "Kubernetes upgrade"), Note("notes/body.md", "Cluster", body: "We run Kubernetes. Kubernetes everywhere.")]);

        Assert.Equal(["notes/k8s.md"], Paths(related));
    }

    [Fact]
    public async Task Words_shared_only_in_the_body_are_not_enough()
    {
        var related = await FindAsync(
            "Rotating mTLS certificates",
            [Note("incidents/outage.md", "API outage", body: "The mTLS certificates expired because rotating them was manual.")]);

        Assert.Empty(related);
    }

    [Fact]
    public async Task The_note_itself_and_the_notes_it_links_to_are_left_out()
    {
        var related = await FindAsync(
            "Rotating mTLS certificates",
            [Note("notes/new.md", "Rotating mTLS certificates"), Note("runbooks/certs.md", "Rotating certificates"), Note("studies/mtls.md", "mTLS certificates explained")],
            excluded: new HashSet<NotePath> { ResultAssert.Success(NotePath.Parse("runbooks/certs.md")) });

        Assert.Equal(["studies/mtls.md"], Paths(related));
    }

    [Fact]
    public async Task At_most_the_limit_in_relevance_order_with_ties_by_project_then_path()
    {
        var related = await FindAsync(
            "Payments ledger reconciliation",
            [
                Note("notes/b-two-terms.md", "Ledger payments"),
                Note("notes/a-two-terms.md", "Ledger payments"),
                Note("projects/payments/notes/z-two-terms.md", "Ledger payments", project: "payments"),
                Note("notes/three-terms.md", "Payments ledger reconciliation"),
                Note("notes/title-and-body.md", "Ledger payments", body: "Ledger, ledger, ledger, payments, payments."),
                Note("notes/c-two-terms.md", "Ledger payments"),
                Note("notes/d-two-terms.md", "Ledger payments"),
            ],
            project: "payments");

        Assert.Equal(
            ["notes/three-terms.md", "notes/title-and-body.md", "projects/payments/notes/z-two-terms.md", "notes/a-two-terms.md", "notes/b-two-terms.md"],
            Paths(related));
    }

    [Fact]
    public async Task The_project_only_breaks_ties()
    {
        var related = await FindAsync(
            "Payments ledger reconciliation",
            [Note("projects/payments/notes/two.md", "Ledger payments", project: "payments"), Note("notes/three.md", "Payments ledger reconciliation")],
            project: "payments");

        Assert.Equal(["notes/three.md", "projects/payments/notes/two.md"], Paths(related));
    }

    [Fact]
    public async Task A_query_of_common_words_only_gives_nothing()
    {
        Assert.Empty(await FindAsync("How to do it", [Note("notes/how.md", "How to do it")]));
    }

    private static Task<IReadOnlyList<RelatedNote>> FindAsync(
        string title,
        ScannedNote[] notes,
        IReadOnlyList<string>? tags = null,
        string? project = null,
        IReadOnlySet<NotePath>? excluded = null) =>
        new KeywordRelatedNotes().FindAsync(
            new RelatedNotesQuery(_self, title, tags ?? [], project, "", excluded ?? new HashSet<NotePath>()),
            notes,
            5,
            TestContext.Current.CancellationToken);

    private static IEnumerable<string> Paths(IReadOnlyList<RelatedNote> related) => related.Select(note => note.Path.Value);

    private static string[] Tags(string tags) => tags.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // Notes about other things, so that the base has a size.
    private static IEnumerable<ScannedNote> Fillers(int count) =>
        Enumerable.Range(0, count).Select(index => Note($"notes/filler-{index}.md", $"Filler {(char)('a' + (index % 26))}{index}"));

    private static ScannedNote Note(string path, string title, string tags = "[]", string body = "Text.", string? project = null)
    {
        var content = $"---\ntitle: \"{title}\"\ntype: note\ntags: {tags}\n{(project is null ? "" : $"project: {project}\n")}created: 2026-12-21\n---\n\n{body}\n";
        var stored = StoredNote.Of(ResultAssert.Success(NotePath.Parse(path)), content);
        return new ScannedNote(stored, ResultAssert.Success(NoteMarkdown.Parse(content)));
    }
}
