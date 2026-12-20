using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class NoteMetadataTests
{
    private static readonly DateOnly _today = new(2026, 12, 4);

    [Fact]
    public void Accepts_only_the_required_fields()
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create(" Title ", "study", null, null, null, _today));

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
            "Title", "note", ["Kubernetes", "#kubernetes", "code  review", "C#", "Segurança"], null, null, _today));

        Assert.Equal(["kubernetes", "code-review", "c#", "segurança"], metadata.Tags);
    }

    [Fact]
    public void Reports_every_problem_at_once()
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create(" ", "recipe", [" "], "Payments Gateway", null, _today));

        Assert.Contains("`title` is required", message, StringComparison.Ordinal);
        Assert.Contains("`type` has an unknown value", message, StringComparison.Ordinal);
        Assert.Contains("`runbook`", message, StringComparison.Ordinal);
        Assert.Contains("`tags`", message, StringComparison.Ordinal);
        Assert.Contains("such as `payments-gateway`", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_spec_names_its_plan()
    {
        var metadata = ResultAssert.Success(NoteMetadata.Create("001 Create the DbContext", "spec", null, "dirf", " migrate ", _today));

        Assert.Equal(NoteType.Spec, metadata.Type);
        Assert.Equal("migrate", metadata.Plan);
        Assert.Null(ResultAssert.Success(NoteMetadata.Create("Title", "note", null, null, " ", _today)).Plan);
    }

    [Fact]
    public void A_spec_requires_a_plan()
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create("001 Create the DbContext", "spec", null, null, null, _today));

        Assert.Contains("`plan` is required for a note of type `spec`", message, StringComparison.Ordinal);
        Assert.Contains("type `plan`", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("note", "`plan` is only for notes of type `spec`. Omit `plan`.")]
    [InlineData("project", "`plan` is only for notes of type `spec`. Omit `plan`.")]
    [InlineData("plan", "A plan is named after its title. Omit `plan`.")]
    public void Refuses_a_plan_for_other_types(string type, string expected)
    {
        Assert.Contains(
            expected,
            ResultAssert.Invalid(NoteMetadata.Create("Title", type, null, null, "migrate", _today)),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("note")]
    [InlineData("plan")]
    public void A_plan_that_must_be_omitted_is_not_also_asked_to_be_a_folder_name(string type)
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create("Title", type, null, null, "My Plan", _today));

        Assert.Contains("Omit `plan`.", message, StringComparison.Ordinal);
        Assert.DoesNotContain("must be the folder name", message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_plan_must_be_a_folder_name()
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create("Title", "spec", null, null, "Migrate to EF Core", _today));

        Assert.Contains("`plan` must be the folder name of the plan", message, StringComparison.Ordinal);
        Assert.Contains("such as `migrate-to-ef-core`", message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_type_only_checks_the_value_of_the_plan()
    {
        var message = ResultAssert.Invalid(NoteMetadata.Create("Title", "recipe", null, null, "migrate", _today));

        Assert.DoesNotContain("`plan` is only", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("two\nlines")]
    [InlineData("two\u2028lines")]
    [InlineData("bell\a")]
    public void Refuses_titles_with_line_breaks_or_control_characters(string title)
    {
        Assert.Contains(
            "single line",
            ResultAssert.Invalid(NoteMetadata.Create(title, "note", null, null, null, _today)),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_the_length_of_the_title()
    {
        ResultAssert.Success(NoteMetadata.Create(new string('a', 200), "note", null, null, null, _today));
        ResultAssert.Invalid(NoteMetadata.Create(new string('a', 201), "note", null, null, null, _today));
    }
}
