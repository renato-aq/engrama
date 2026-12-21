namespace Engrama.Core.Notes.Links;

public enum LinkOutcome
{
    Resolved,
    Ambiguous,
    Unresolved,
}

/// <summary>
/// Where a link points (ADR-008, rules 5 to 8).
/// </summary>
/// <param name="Target">The note, when the link is resolved.</param>
/// <param name="Heading">
/// The heading after <c>#</c>, kept in the stored link and not checked (rule 3). For an ambiguous link, the
/// heading of the title that tied.
/// </param>
/// <param name="Candidates">The notes that tie, when the link is ambiguous, in path order.</param>
/// <param name="ByPath">Whether the target was written as a path rather than a title.</param>
public sealed record LinkResolution(
    LinkOutcome Outcome, LinkCandidate? Target, string? Heading, IReadOnlyList<LinkCandidate> Candidates, bool ByPath)
{
    private static readonly LinkResolution _unresolved = new(LinkOutcome.Unresolved, null, null, [], ByPath: false);

    /// <param name="project">The project of the linking note, which wins between repeated titles.</param>
    public static LinkResolution Of(WikiLink link, string? project, LinkCatalog catalog)
    {
        // Rule 5: a path wins. It is validated like every path from a client, so a target that would leave
        // the knowledge base is read as a title.
        var hash = link.Target.IndexOf('#', StringComparison.Ordinal);
        var name = hash < 0 ? link.Target : link.Target[..hash].TrimEnd();
        var pathText = name.EndsWith(NotePath.Extension, StringComparison.Ordinal) ? name : name + NotePath.Extension;

        if (NotePath.Parse(pathText).TryGetValue(out var path, out _) && catalog.ByPath(path) is { } byPath)
        {
            return new LinkResolution(LinkOutcome.Resolved, byPath, HeadingAfter(link.Target, hash), [], ByPath: true);
        }

        // Rules 6 to 8: a title. A `#` can also be part of a title, as in "C# tips", so the whole target is
        // tried first, then the target cut at each `#`, from the last one.
        foreach (var cut in Cuts(link.Target))
        {
            var candidates = catalog.ByKey(LinkKey.Of(cut < 0 ? link.Target : link.Target[..cut]));
            if (candidates.Count > 0)
            {
                return Choose(candidates, project, HeadingAfter(link.Target, cut));
            }
        }

        return _unresolved;
    }

    /// <summary>
    /// Whether the link, when it does not point to a path, could point to a note with this key: the notes
    /// that were waiting for a new title (rule 15).
    /// </summary>
    public static bool Awaits(WikiLink link, string key, LinkCatalog catalog)
    {
        if (key.Length == 0 || Of(link, null, catalog).ByPath)
        {
            return false;
        }

        return Cuts(link.Target).Any(cut => LinkKey.Of(cut < 0 ? link.Target : link.Target[..cut]) == key);
    }

    private static LinkResolution Choose(IReadOnlyList<LinkCandidate> candidates, string? project, string? heading)
    {
        if (candidates.Count == 1)
        {
            return new LinkResolution(LinkOutcome.Resolved, candidates[0], heading, [], ByPath: false);
        }

        var sameProject = candidates.Where(candidate => candidate.Project == project).ToList();
        if (sameProject.Count == 1)
        {
            return new LinkResolution(LinkOutcome.Resolved, sameProject[0], heading, [], ByPath: false);
        }

        // The tie is among the notes of the same project when there are several, and among all otherwise.
        return new LinkResolution(LinkOutcome.Ambiguous, null, heading, sameProject.Count > 1 ? sameProject : candidates, ByPath: false);
    }

    // -1 stands for the whole target.
    private static IEnumerable<int> Cuts(string target)
    {
        yield return -1;

        for (var hash = target.LastIndexOf('#'); hash > 0; hash = target.LastIndexOf('#', hash - 1))
        {
            yield return hash;
        }
    }

    private static string? HeadingAfter(string target, int hash)
    {
        if (hash < 0)
        {
            return null;
        }

        var heading = target[(hash + 1)..].Trim();
        return heading.Length > 0 ? heading : null;
    }
}
