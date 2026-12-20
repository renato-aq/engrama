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
    Note,
    Project,
    Plan,
    Spec,
}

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
        NoteType.Note => "note",
        NoteType.Project => "project",
        NoteType.Plan => "plan",
        NoteType.Spec => "spec",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public static bool TryParse(string name, out NoteType type) => _byName.TryGetValue(name, out type);
}
