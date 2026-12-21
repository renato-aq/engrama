using Engrama.Core.Notes.Links;
using Xunit;

namespace Engrama.Core.Tests.Notes.Links;

// ADR-008, rules 1 to 4.
public class WikiLinkTests
{
    [Fact]
    public void Finds_links_with_their_position_target_and_shown_text()
    {
        const string Body = "See [[Deploy]] and [[ Backup | the backup ]].";

        var links = WikiLink.Extract(Body);

        Assert.Equal(2, links.Count);
        Assert.Equal(new WikiLink(4, "[[Deploy]]", "Deploy", null), links[0]);
        Assert.Equal(new WikiLink(19, "[[ Backup | the backup ]]", "Backup", " the backup "), links[1]);
        Assert.Equal("[[Deploy]]", Body.Substring(links[0].Start, links[0].Length));
    }

    [Fact]
    public void The_first_pipe_ends_the_target_and_a_heading_stays_in_it()
    {
        var link = Assert.Single(WikiLink.Extract("[[Deploy#Rollback|steps|more]]"));

        Assert.Equal("Deploy#Rollback", link.Target);
        Assert.Equal("steps|more", link.ShownText);
    }

    [Theory]
    [InlineData("[[]]")]
    [InlineData("[[  ]]")]
    [InlineData("[[ |shown]]")]
    [InlineData("[[Deploy\n]]")]
    [InlineData("[[Deploy")]
    [InlineData("[Deploy]")]
    public void Ignores_what_is_not_a_link(string body)
    {
        Assert.Empty(WikiLink.Extract(body));
    }

    [Fact]
    public void A_blank_shown_text_counts_as_none()
    {
        Assert.Null(Assert.Single(WikiLink.Extract("[[Deploy| ]]")).ShownText);
    }

    [Theory]
    [InlineData("```\n[[Deploy]]\n```\n[[Backup]]")]
    [InlineData("~~~markdown\n[[Deploy]]\n~~~\n[[Backup]]")]
    [InlineData("   ```\n[[Deploy]]\n   ```\n[[Backup]]")]
    [InlineData("````\n```\n[[Deploy]]\n```\n````\n[[Backup]]")]
    [InlineData("```\n[[Deploy]]\n~~~\n```\n[[Backup]]")]
    [InlineData("```\r\n[[Deploy]]\r\n```\r\n[[Backup]]")]
    public void Skips_fenced_code_blocks(string body)
    {
        Assert.Equal(["[[Backup]]"], WikiLink.Extract(body).Select(link => link.Text));
    }

    [Fact]
    public void An_unclosed_fence_hides_the_rest_of_the_body()
    {
        Assert.Empty(WikiLink.Extract("```\n[[Deploy]]\n\n[[Backup]]"));
    }

    // Finding 2: fences inside list items and block quotes are fences too.
    [Theory]
    [InlineData("1. Step:\n\n    ```\n    [[Deploy]]\n    ```\n[[Backup]]")]
    [InlineData("- Step:\n\t```bash\n\tif [[ -f \"$file\" ]]; then\n\t```\n[[Backup]]")]
    [InlineData("> ```\n> [[Deploy]]\n> ```\n[[Backup]]")]
    [InlineData(">> ~~~\n>> [[Deploy]]\n>> ~~~\n[[Backup]]")]
    [InlineData("        ```\n[[Deploy]]\n        ```\n[[Backup]]")]
    public void Skips_fences_at_any_indentation_and_in_block_quotes(string body)
    {
        Assert.Equal(["[[Backup]]"], WikiLink.Extract(body).Select(link => link.Text));
    }

    // Finding 5: a backtick "fence" with a backtick after it is inline code.
    [Fact]
    public void A_line_that_starts_with_a_long_code_span_is_not_a_fence()
    {
        const string Body = "```[[Note]]``` is the syntax.\n\nSee [[Deploy]].\n\n```\nif [[ Deploy ]]; then\n```\nAfter [[Rollback]]";

        Assert.Equal(["[[Deploy]]", "[[Rollback]]"], WikiLink.Extract(Body).Select(link => link.Text));
    }

    [Fact]
    public void A_tilde_fence_may_have_backticks_in_its_info_string()
    {
        Assert.Equal(["[[Backup]]"], WikiLink.Extract("~~~ `x`\n[[Deploy]]\n~~~\n[[Backup]]").Select(link => link.Text));
    }

    // Finding 9: text that is not a link.
    [Theory]
    [InlineData("\\[[Deploy]]")]
    [InlineData("[[Deploy]](https://example.com)")]
    [InlineData("[[1]](https://x)")]
    [InlineData("![[diagram.png]]")]
    [InlineData("![[specs/report.pdf#page=2]]")]
    [InlineData("![[Photo.JPEG|300]]")]
    public void Escaped_links_markdown_link_texts_and_attachment_embeds_are_not_links(string body)
    {
        Assert.Empty(WikiLink.Extract(body));
    }

    [Fact]
    public void An_embed_of_a_note_is_a_link_with_its_exclamation_mark()
    {
        var links = WikiLink.Extract("![[Diagram]] and ![[notes/plan.md]] and [[diagram.png]]");

        Assert.Equal(["![[Diagram]]", "![[notes/plan.md]]", "[[diagram.png]]"], links.Select(link => link.Text));
        Assert.Equal([true, true, false], links.Select(link => link.IsEmbed));
        Assert.Equal(0, links[0].Start);
    }

    // Finding 3: a link to a heading of the same note.
    [Theory]
    [InlineData("[[#Rollback]]")]
    [InlineData("[[#^block-id|see below]]")]
    public void A_target_that_starts_with_a_hash_is_inside_the_note(string body)
    {
        Assert.True(Assert.Single(WikiLink.Extract(body)).IsInNote);
    }

    // Finding 1: `\|` in tables.
    [Fact]
    public void An_escaped_pipe_separates_target_and_shown_text()
    {
        var link = Assert.Single(WikiLink.Extract("[[Deploy\\|the deploy]]"));

        Assert.Equal("Deploy", link.Target);
        Assert.Equal("the deploy", link.ShownText);
        Assert.True(link.EscapedPipe);
        Assert.Equal("\\|", link.Separator);
    }

    [Theory]
    [InlineData("| Step | Note |\n|---|---|\n| 1 | [[Deploy]] |", true)]
    [InlineData("Step | Note\n--- | ---\n1 | [[Deploy]]", true)]
    [InlineData("| [[Deploy]] |", true)]
    [InlineData("> | a | b |\n> |---|---|\n> | 1 | [[Deploy]] |", true)]
    [InlineData("> [!note]\n> a | b\n> --- | ---\n> 1 | [[Deploy]]", true)]
    [InlineData("> | a |\n> |---|\n>\n> [[Deploy]]", false)]
    [InlineData("Choose A | B, see [[Deploy]].", false)]
    [InlineData("| Step |\n|---|\n\n[[Deploy]]", false)]
    [InlineData("A paragraph with [[Deploy]].\n\n---\n", false)]
    public void Knows_when_a_link_is_in_a_table_row(string body, bool inTable)
    {
        var link = Assert.Single(WikiLink.Extract(body));

        Assert.Equal(inTable, link.InTable);
        Assert.Equal(inTable ? "\\|" : "|", link.Separator);
    }

    [Theory]
    [InlineData("Write `[[Deploy]]` to link, as in [[Backup]].")]
    [InlineData("Write ``[[Deploy]] ` x`` to link, as in [[Backup]].")]
    public void Skips_inline_code_spans(string body)
    {
        Assert.Equal(["[[Backup]]"], WikiLink.Extract(body).Select(link => link.Text));
    }

    [Fact]
    public void An_unclosed_backtick_is_plain_text()
    {
        Assert.Equal(["[[Deploy]]"], WikiLink.Extract("A ` and [[Deploy]]").Select(link => link.Text));
    }

    [Fact]
    public void The_innermost_link_wins()
    {
        var link = Assert.Single(WikiLink.Extract("[[a [[Deploy]]"));

        Assert.Equal("Deploy", link.Target);
        Assert.Equal(4, link.Start);
    }

    [Fact]
    public void A_title_with_closing_brackets_ends_at_the_first_ones()
    {
        var link = Assert.Single(WikiLink.Extract("[[Arrays [x]] notes]]"));

        Assert.Equal("Arrays [x", link.Target);
    }

    [Fact]
    public void Finds_several_links_on_one_line_and_on_later_lines()
    {
        var links = WikiLink.Extract("[[A]][[B]]\n- [[C|c]] `x` [[D]]");

        Assert.Equal(["A", "B", "C", "D"], links.Select(link => link.Target));
    }

    [Fact]
    public void An_embed_starts_at_its_exclamation_mark()
    {
        var link = Assert.Single(WikiLink.Extract("See ![[Diagram]]"));

        Assert.Equal(4, link.Start);
        Assert.Equal("![[Diagram]]", link.Text);
    }
}
