using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class NoteTypesTests
{
    public static TheoryData<NoteType> AllTypes => [.. Enum.GetValues<NoteType>()];

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void Every_type_says_when_to_use_it_with_an_example(NoteType type)
    {
        var guidance = NoteTypes.GuidanceOf(type);

        Assert.False(string.IsNullOrWhiteSpace(guidance.WhenToUse));
        Assert.False(string.IsNullOrWhiteSpace(guidance.Example));
        Assert.EndsWith(".", guidance.WhenToUse, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', guidance.WhenToUse + guidance.Example);
        Assert.DoesNotContain('"', guidance.Example);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void Every_example_is_a_valid_title(NoteType type)
    {
        Assert.NotEmpty(Slug.From(NoteTypes.GuidanceOf(type).Example));
        Assert.True(NoteTypes.GuidanceOf(type).Example.Length <= NoteMetadata.MaxTitleLength);
    }

    // The guidance of a type names the neighbour it is easily confused with.
    [Theory]
    [InlineData(NoteType.Study, NoteType.Note)]
    [InlineData(NoteType.Snippet, NoteType.Runbook)]
    [InlineData(NoteType.Runbook, NoteType.Snippet)]
    [InlineData(NoteType.Adr, NoteType.Plan)]
    [InlineData(NoteType.Plan, NoteType.Adr)]
    [InlineData(NoteType.Meeting, NoteType.Note)]
    [InlineData(NoteType.Plan, NoteType.Spec)]
    [InlineData(NoteType.Spec, NoteType.Plan)]
    [InlineData(NoteType.Incident, NoteType.Runbook)]
    [InlineData(NoteType.Runbook, NoteType.Incident)]
    [InlineData(NoteType.Reference, NoteType.Adr)]
    [InlineData(NoteType.Adr, NoteType.Reference)]
    [InlineData(NoteType.Reference, NoteType.Study)]
    [InlineData(NoteType.Study, NoteType.Reference)]
    [InlineData(NoteType.Reference, NoteType.Runbook)]
    [InlineData(NoteType.Runbook, NoteType.Reference)]
    [InlineData(NoteType.Reference, NoteType.Project)]
    [InlineData(NoteType.Project, NoteType.Reference)]
    [InlineData(NoteType.Wiki, NoteType.Reference)]
    [InlineData(NoteType.Wiki, NoteType.Study)]
    [InlineData(NoteType.Wiki, NoteType.Project)]
    public void The_guidance_tells_neighbours_apart(NoteType type, NoteType neighbour)
    {
        Assert.Contains(NoteTypes.NameOf(neighbour), NoteTypes.GuidanceOf(type).WhenToUse, StringComparison.Ordinal);
    }

    // ADR-013, rules 4 and 17: a project has no wiki page.
    [Fact]
    public void The_wiki_guidance_leaves_projects_to_their_overview()
    {
        var guidance = NoteTypes.GuidanceOf(NoteType.Wiki).WhenToUse;

        Assert.DoesNotContain("project", guidance.Split(". ")[0], StringComparison.Ordinal);
        Assert.Contains("the project overview is a project", guidance, StringComparison.Ordinal);
    }

    [Fact]
    public void An_adr_may_be_proposed_or_taken_as_its_template_says()
    {
        var guidance = NoteTypes.GuidanceOf(NoteType.Adr).WhenToUse;

        Assert.Contains("proposed or taken", guidance, StringComparison.Ordinal);
        Assert.Contains("Proposed", NoteTemplates.For(NoteType.Adr), StringComparison.Ordinal);
    }

    // A vendor API or a standard the user consults is a reference, even though it comes from outside;
    // a study is general knowledge the user learned and wrote up.
    [Fact]
    public void Reference_and_study_are_told_apart_by_what_the_note_is_for_not_by_where_it_comes_from()
    {
        var reference = NoteTypes.GuidanceOf(NoteType.Reference).WhenToUse;
        var study = NoteTypes.GuidanceOf(NoteType.Study).WhenToUse;

        Assert.Contains("vendor APIs or standards the user consults", reference, StringComparison.Ordinal);
        Assert.Contains("general knowledge the user learned and wrote up is a study", reference, StringComparison.Ordinal);
        Assert.DoesNotContain("outside source", reference, StringComparison.Ordinal);
        Assert.StartsWith("General knowledge the user learned", study, StringComparison.Ordinal);
        Assert.Contains("vendor API or standard is a reference", study, StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_comes_after_the_specific_knowledge_types_and_before_note()
    {
        var names = NoteTypes.Names.ToList();

        Assert.Equal(names.IndexOf("study") + 1, names.IndexOf("reference"));
        Assert.Equal(names.IndexOf("reference") + 1, names.IndexOf("note"));
    }

    // ADR-011, rule 15: the order of the types is the order of their lines in the instructions.
    [Fact]
    public void The_wiki_comes_between_note_and_project()
    {
        var names = NoteTypes.Names.ToList();

        Assert.Equal(["note", "wiki", "project"], names.Skip(names.IndexOf("note")).Take(3));
    }

    [Fact]
    public void A_note_is_the_last_resort()
    {
        Assert.Contains("last resort", NoteTypes.GuidanceOf(NoteType.Note).WhenToUse, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_value_has_no_guidance()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NoteTypes.GuidanceOf((NoteType)99));
    }
}
