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
}
