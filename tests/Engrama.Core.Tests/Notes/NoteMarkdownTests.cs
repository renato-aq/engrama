using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class NoteMarkdownTests
{
    private const string Example =
        """
        ---
        title: Rotating mTLS certificates without downtime
        type: runbook
        tags: [kubernetes, security, certificates]
        project: payments-gateway
        created: 2026-12-02
        ---

        ## Context

        Text.

        """;

    [Fact]
    public void Reads_the_fields_and_the_body()
    {
        var note = ResultAssert.Success(NoteMarkdown.Parse(Example));

        Assert.Equal("Rotating mTLS certificates without downtime", note.Metadata.Title);
        Assert.Equal(NoteType.Runbook, note.Metadata.Type);
        Assert.Equal(["kubernetes", "security", "certificates"], note.Metadata.Tags);
        Assert.Equal("payments-gateway", note.Metadata.Project);
        Assert.Equal(new DateOnly(2026, 12, 2), note.Metadata.Created);
        Assert.Equal("## Context\n\nText.\n", note.Body);
    }

    [Theory]
    [InlineData("---\ntitle: A\n---\nBody", 17)]
    [InlineData("---\r\ntitle: A\r\n---\r\n\r\nBody", 20)]
    [InlineData("\uFEFF---\ntitle: A\n---  \nBody", 20)]
    [InlineData("---\ntitle: A\n---", 16)]
    [InlineData("---\ntitle: X\ntype: note\ncreated: 2026-12-01\r---\nbody", 48)]
    [InlineData("---\rtitle: X\rtype: note\rcreated: 2026-12-01\r---\rbody", 48)]
    [InlineData("No front matter", -1)]
    [InlineData("---\ntitle: A\n", -1)]
    public void Finds_where_the_body_starts(string markdown, int expected)
    {
        Assert.Equal(expected, NoteMarkdown.BodyOffset(markdown));
    }

    // Finding 7: one splitter, so that the offset always agrees with what Parse reads.
    [Theory]
    [InlineData("---\ntitle: X\ntype: note\ncreated: 2026-12-01\r---\nbody")]
    [InlineData("---\rtitle: X\rtype: note\rcreated: 2026-12-01\r---\rbody")]
    [InlineData("\uFEFF---\r\ntitle: X\r\ntype: note\r\ncreated: 2026-12-01\r\n---\r\n\r\nbody")]
    public void The_body_at_the_offset_is_the_body_that_parse_reads(string markdown)
    {
        var note = ResultAssert.Success(NoteMarkdown.Parse(markdown));

        Assert.Equal(note.Body, markdown[NoteMarkdown.BodyOffset(markdown)..].TrimStart('\r', '\n'));
    }

    [Fact]
    public void Writes_the_documented_format()
    {
        Assert.Equal(Example, NoteMarkdown.Write(ResultAssert.Success(NoteMarkdown.Parse(Example))));
    }

    [Fact]
    public void Reads_and_writes_the_plan_of_a_spec()
    {
        const string Spec = "---\ntitle: \"001 Create the DbContext\"\ntype: spec\nproject: dirf\nplan: migrate-to-ef-core\ncreated: 2026-12-20\n---\n\n## Goal\n";

        var note = ResultAssert.Success(NoteMarkdown.Parse(Spec));

        Assert.Equal("migrate-to-ef-core", note.Metadata.Plan);
        Assert.Equal(Spec, NoteMarkdown.Write(note));
    }

    [Fact]
    public void Notes_without_a_plan_keep_parsing()
    {
        Assert.Null(ResultAssert.Success(NoteMarkdown.Parse(Example)).Metadata.Plan);
    }

    [Theory]
    [InlineData("type: spec\n", "`plan` is required")]
    [InlineData("type: note\nplan: migrate\n", "`plan` is only for notes of type `spec`")]
    [InlineData("type: spec\nplan: [a, b]\n", "`plan` must be text")]
    public void Refuses_a_plan_that_does_not_fit_the_type(string fields, string expected)
    {
        var markdown = $"---\ntitle: Title\n{fields}created: 2026-12-20\n---\n\nBody\n";

        Assert.Contains(expected, ResultAssert.Invalid(NoteMarkdown.Parse(markdown)), StringComparison.Ordinal);
    }

    [Fact]
    public void Omits_empty_optional_fields()
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create("Title", "note", [], null, null, new(2026, 12, 4)));

        Assert.Equal(
            "---\ntitle: Title\ntype: note\ncreated: 2026-12-04\n---\n\nBody\n",
            NoteMarkdown.Write(new Note(metadata, "Body")));
    }

    [Theory]
    [InlineData("Deploy: the hard way")]
    [InlineData("C# tips #1")]
    [InlineData("- a dash")]
    [InlineData("\"quoted\" and 'single' \\ backslash")]
    [InlineData("null")]
    [InlineData("~")]
    [InlineData("true")]
    [InlineData("2026")]
    [InlineData("2026-12-04")]
    [InlineData("---")]
    [InlineData("{braces} [brackets]")]
    [InlineData("&anchor *alias !tag %directive @at `tick`")]
    [InlineData("*alias")]
    [InlineData("Rotação de certificados 🔐")]
    public void Preserves_titles_and_tags_with_special_characters(string text)
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create(text, "note", ["a", text], null, null, new(2026, 12, 4)));

        var read = ResultAssert.Success(NoteMarkdown.Parse(NoteMarkdown.Write(new Note(metadata, "Body")))).Metadata;

        Assert.Equal(text, read.Title);
        Assert.Equal(metadata.Tags, read.Tags);
    }

    [Fact]
    public void Keeps_long_titles_on_one_line()
    {
        var title = string.Join(' ', Enumerable.Repeat("word:", 30));
        var metadata = ResultAssert.Success(NoteMetadata.Create(title, "note", null, null, null, new(2026, 12, 4)));

        Assert.Equal(7, NoteMarkdown.Write(new Note(metadata, "Body")).Split('\n').Length - 1);
    }

    [Fact]
    public void Reads_files_edited_in_other_tools()
    {
        const string Markdown =
            "\uFEFF---\r\ntitle: 'Title' # comment\r\ntype: note\r\naliases:\r\n  - x: {y: [z]}\r\n"
            + "tags:\r\n  - one\r\n  - Two\r\nproject:\r\ncreated: 2026-12-02\r\n---\r\nBody\r\n---\r\nMore";

        var note = ResultAssert.Success(NoteMarkdown.Parse(Markdown));

        Assert.Equal("Title", note.Metadata.Title);
        Assert.Equal(["one", "two"], note.Metadata.Tags);
        Assert.Null(note.Metadata.Project);
        Assert.Equal("Body\r\n---\r\nMore", note.Body);
    }

    [Theory]
    [InlineData("")]
    [InlineData("# Only a heading")]
    [InlineData("---\ntitle: Not closed")]
    public void Refuses_notes_without_front_matter(string markdown)
    {
        Assert.Contains(
            "must start with front matter",
            ResultAssert.Invalid(NoteMarkdown.Parse(markdown)),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Says_where_the_yaml_is_invalid()
    {
        var message = ResultAssert.Invalid(NoteMarkdown.Parse(
            "---\ntype: note\ntitle: Deploy: the hard way\ncreated: 2026-12-02\n---\n"));

        Assert.Contains("near line 3", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_every_missing_field_at_once()
    {
        var message = ResultAssert.Invalid(NoteMarkdown.Parse("---\n---\nBody"));

        Assert.Contains("`title`", message, StringComparison.Ordinal);
        Assert.Contains("`type`", message, StringComparison.Ordinal);
        Assert.Contains("`created`", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("title: [a]", "`title` must be text")]
    [InlineData("title: *unknown", "`title` must be text")]
    [InlineData("tags: kubernetes", "`tags` must be a list")]
    [InlineData("tags: [[a]]", "`tags` must be a list")]
    [InlineData("tags: {a: b}", "`tags` must be a list")]
    [InlineData("created: 02/12/2026", "`created` is required and must be a date")]
    [InlineData("created: 2026-02-30", "`created` is required and must be a date")]
    [InlineData("type: note\ntype: study", "`type` appears more than once")]
    [InlineData("- a\n- b", "must be a list of `field: value` lines")]
    public void Explains_invalid_fields(string yaml, string expected)
    {
        Assert.Contains(
            expected,
            ResultAssert.Invalid(NoteMarkdown.Parse($"---\n{yaml}\n---\n")),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Survives_deeply_nested_yaml()
    {
        var depth = (NoteMarkdown.MaxFrontMatterLength / 2) - 10;
        var nested = new string('[', depth) + new string(']', depth);

        // The outcome does not matter: a stack overflow would end the process.
        NoteMarkdown.Parse($"---\nother: {nested}\n---\n").TryGetValue(out _, out _);
    }

    [Fact]
    public void Limits_the_length_of_the_front_matter()
    {
        var comment = new string('#', NoteMarkdown.MaxFrontMatterLength);

        Assert.Contains(
            "The maximum is 16000",
            ResultAssert.Invalid(NoteMarkdown.Parse($"---\n{comment}\n---\n")),
            StringComparison.Ordinal);
    }
}
