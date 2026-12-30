using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class NoteTemplatesTests
{
    public static TheoryData<NoteType> TypesWithTemplate =>
        [.. Enum.GetValues<NoteType>().Where(type => type != NoteType.Note)];

    [Theory]
    [MemberData(nameof(TypesWithTemplate))]
    public void Every_type_has_a_template_with_sections_and_no_front_matter(NoteType type)
    {
        Assert.StartsWith("## ", NoteTemplates.For(type), StringComparison.Ordinal);
    }

    [Fact]
    public void Free_form_notes_have_no_template()
    {
        Assert.Null(NoteTemplates.For(NoteType.Note));
    }

    [Fact]
    public void Lists_the_sections_of_a_template()
    {
        Assert.Equal(
            ["Status", "Context", "Decision", "Alternatives considered", "Consequences"],
            NoteTemplates.SectionsOf(NoteType.Adr));
        Assert.Empty(NoteTemplates.SectionsOf(NoteType.Note));
    }

    [Fact]
    public void References_have_their_own_sections()
    {
        Assert.Equal(["Summary", "How it works", "Components", "Caveats", "Sources"], NoteTemplates.SectionsOf(NoteType.Reference));
    }

    [Fact]
    public void Wiki_pages_have_their_own_sections()
    {
        Assert.Equal(["Summary", "What we know", "Related notes", "Open questions"], NoteTemplates.SectionsOf(NoteType.Wiki));
    }

    [Fact]
    public void Plans_and_specs_have_their_own_sections()
    {
        Assert.Equal(["Goal", "Context", "Steps", "Risks", "Specs"], NoteTemplates.SectionsOf(NoteType.Plan));
        Assert.Equal(["Goal", "Scope", "Acceptance criteria", "Dependencies"], NoteTemplates.SectionsOf(NoteType.Spec));
    }
}
