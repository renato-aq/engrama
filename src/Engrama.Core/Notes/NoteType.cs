using System.Collections.Frozen;

namespace Engrama.Core.Notes;

public enum NoteType
{
    Adr,
    Runbook,
    Incident,
    Snippet,
    Meeting,
    Study,
    Reference,
    Note,
    Wiki,
    Project,
    Plan,
    Spec,
}

/// <summary>
/// When the assistant should choose a type of note. Engrama has no LLM of its own, so this text, sent in the
/// server instructions, is what decides where notes go.
/// </summary>
/// <param name="WhenToUse">What the note holds, and how it differs from the types it is easily confused with.</param>
/// <param name="Example">A typical title.</param>
public sealed record NoteTypeGuidance(string WhenToUse, string Example);

public static class NoteTypes
{
    private static readonly FrozenDictionary<string, NoteType> _byName =
        Enum.GetValues<NoteType>().ToFrozenDictionary(NameOf, StringComparer.Ordinal);

    /// <summary>
    /// The names used in the front matter, in declaration order.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = [.. Enum.GetValues<NoteType>().Select(NameOf)];

    public static string NameOf(NoteType type) => type switch
    {
        NoteType.Adr => "adr",
        NoteType.Runbook => "runbook",
        NoteType.Incident => "incident",
        NoteType.Snippet => "snippet",
        NoteType.Meeting => "meeting",
        NoteType.Study => "study",
        NoteType.Reference => "reference",
        NoteType.Note => "note",
        NoteType.Wiki => "wiki",
        NoteType.Project => "project",
        NoteType.Plan => "plan",
        NoteType.Spec => "spec",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public static bool TryParse(string name, out NoteType type) => _byName.TryGetValue(name, out type);

    /// <summary>
    /// Every type needs guidance: a new type without it fails the tests.
    /// </summary>
    public static NoteTypeGuidance GuidanceOf(NoteType type) => type switch
    {
        NoteType.Adr => new(
            "A decision about architecture or technology, proposed or taken, with the options rejected and why. The work to carry it out is a plan; how the system works today is a reference.",
            "Use PostgreSQL for the payments ledger"),
        NoteType.Runbook => new(
            "Steps to repeat whenever a task or alert comes up, with commands and checks. One failure that happened is an incident; one piece of code to reuse is a snippet; how the system works, to consult rather than execute, is a reference.",
            "Restoring a PostgreSQL backup"),
        NoteType.Incident => new(
            "One failure that happened: impact, timeline, root cause and fix. The steps for next time go in a runbook.",
            "API outage on 2026-11-20"),
        NoteType.Snippet => new(
            "A piece of code, a command or a configuration to copy and adapt. A procedure of several steps is a runbook.",
            "Retry HTTP calls with Polly"),
        NoteType.Meeting => new(
            "What was said and decided in one meeting or call, with participants and action items. Even a short call is a meeting, not a note. Put the date in the title.",
            "Weekly sync 2026-12-08"),
        NoteType.Study => new(
            "General knowledge the user learned from a course, book, article or experiment, written up in their own words. Prefer it to note for anything learned. Material to consult about a specific system, domain, vendor API or standard is a reference.",
            "RAG chunking strategies"),
        NoteType.Reference => new(
            "How a system, module or domain works or is today, to consult: architecture, flows such as authentication, database maps, business rules, glossaries, and the vendor APIs or standards the user consults. It describes what exists: the decision behind it is an adr, steps to execute are a runbook, the project overview is a project, and general knowledge the user learned and wrote up is a study.",
            "Authentication flow of the payments API"),
        NoteType.Note => new(
            "The last resort, only when no other type fits, such as a loose idea or a list.",
            "Ideas for the team offsite"),
        NoteType.Wiki => new(
            "A summary of what is known about a subject, such as a technology, a company or a project, with links to the notes that hold the detail. How something works, in detail, is a reference; what the user learned from a source is a study; the project overview is a project.",
            "mTLS"),
        NoteType.Project => new(
            "The overview of a project, one per project: what it is and where it stands. Saving it creates the project. Detail about one part of it goes in a reference.",
            "Payments Gateway"),
        NoteType.Plan => new(
            "Work still to do, in several steps: goal, context, steps, risks and the list of its specs. Save it before its specs. The decision behind the work is an adr.",
            "Migrate to EF Core"),
        NoteType.Spec => new(
            "One step of a plan, small enough to implement and review alone, with acceptance criteria. It needs the plan field, and its title starts with its number.",
            "001 Create the DbContext"),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };
}
