namespace Engrama.Core.Notes.Links;

/// <summary>
/// A note that a link can point to (ADR-008, rule 7).
/// </summary>
/// <param name="Title">The title of the front matter or, without valid front matter, the file name.</param>
/// <param name="Project">The <c>project</c> of the front matter, which decides between repeated titles.</param>
public sealed record LinkCandidate(NotePath Path, string Title, string? Project)
{
    public static LinkCandidate Of(ScannedNote note) => new(note.Path, note.Title, note.Note?.Metadata.Project);
}

/// <summary>
/// The notes of the knowledge base, by path and by the key of their title (ADR-008, rule 16).
/// </summary>
public sealed class LinkCatalog
{
    private readonly Dictionary<string, LinkCandidate> _byPath;
    private readonly ILookup<string, LinkCandidate> _byKey;

    /// <param name="candidates">One per path. A later candidate replaces an earlier one with the same path.</param>
    public LinkCatalog(IEnumerable<LinkCandidate> candidates)
    {
        _byPath = new Dictionary<string, LinkCandidate>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            _byPath[candidate.Path.Value] = candidate;
        }

        _byKey = _byPath.Values
            .OrderBy(candidate => candidate.Path.Value, StringComparer.Ordinal)
            .ToLookup(candidate => LinkKey.Of(candidate.Title), StringComparer.Ordinal);
    }

    public LinkCandidate? ByPath(NotePath path) => _byPath.GetValueOrDefault(path.Value);

    /// <summary>
    /// In path order. Nothing matches an empty key.
    /// </summary>
    public IReadOnlyList<LinkCandidate> ByKey(string key) => key.Length == 0 ? [] : [.. _byKey[key]];
}
