using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class NoteMetadataTests
{
    private static readonly DateOnly _today = new(2026, 12, 4);

    [Fact]
    public void Accepts_only_the_required_fields()
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create(" Title ", "study", null, null, _today));

        Assert.Equal("Title", metadata.Title);
        Assert.Equal(NoteType.Study, metadata.Type);
        Assert.Empty(metadata.Tags);
        Assert.Null(metadata.Project);
        Assert.Equal(_today, metadata.Created);
    }

    [Fact]
    public void Normalizes_tags()
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create(
            "Title", "note", ["Kubernetes", "#kubernetes", "code  review", "C#", "Segurança"], null, _today));

        Assert.Equal(["kubernetes", "code-review", "c#", "segurança"], metadata.Tags);
    }

    [Fact]
    public void Reports_every_problem_at_once()
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create(" ", "recipe", [" "], "Payments Gateway", _today));

        Assert.Contains("`title` is required", message, StringComparison.Ordinal);
        Assert.Contains("`type` has an unknown value", message, StringComparison.Ordinal);
        Assert.Contains("`runbook`", message, StringComparison.Ordinal);
        Assert.Contains("`tags`", message, StringComparison.Ordinal);
        Assert.Contains("such as `payments-gateway`", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("two\nlines")]
    [InlineData("two\u2028lines")]
    [InlineData("bell\a")]
    public void Refuses_titles_with_line_breaks_or_control_characters(string title)
    {
        Assert.Contains(
            "single line",
            ResultAssert.Invalid(NoteMetadata.Create(title, "note", null, null, _today)),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_the_length_of_the_title()
    {
        ResultAssert.Success(NoteMetadata.Create(new string('a', 200), "note", null, null, _today));
        ResultAssert.Invalid(NoteMetadata.Create(new string('a', 201), "note", null, null, _today));
    }
}
