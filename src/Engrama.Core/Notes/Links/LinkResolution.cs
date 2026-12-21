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
/// <param name="ByPath">Whether the target was read as a path rather than a title.</param>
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

        // A target with folders, all of them slugs, has the shape of every path Engrama writes. It is a path
        // and only a path, so a stored link whose note is gone stays unresolved instead of finding another
        // note by its words. Titles with a slash, such as "CI/CD pipeline", are not all slugs.
        if (IsPathShaped(pathText))
        {
            return _unresolved with { ByPath = true };
        }

        // Rules 6 to 8: a title. A `#` can also be part of a title, as in "C# tips", so the whole target is
        // tried first, then the target cut at each `#`, from the last one.
        foreach (var cut in Cuts(link.Target))
        {
            var title = cut < 0 ? link.Target : link.Target[..cut];
            var candidates = catalog.ByKey(LinkKey.Of(title));
            if (candidates.Count > 0)
            {
                return Choose(candidates, title.Trim(), project, HeadingAfter(link.Target, cut));
            }
        }

        return _unresolved;
    }

    private static bool IsPathShaped(string pathText)
    {
        var segments = pathText[..^NotePath.Extension.Length].Split('/');
        return segments.Length > 1 && segments.All(Slug.IsValid);
    }

    private static LinkResolution Choose(IReadOnlyList<LinkCandidate> candidates, string typed, string? project, string? heading)
    {
        if (candidates.Count == 1)
        {
            return new LinkResolution(LinkOutcome.Resolved, candidates[0], heading, [], ByPath: false);
        }

        // A title that is the typed one, except for case, wins before the project decides: the key alone
        // cannot tell "C# guide" from "C++ guide".
        var exact = candidates.Where(candidate => candidate.Title.Trim().Equals(typed, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count > 0)
        {
            candidates = exact;
            if (candidates.Count == 1)
            {
                return new LinkResolution(LinkOutcome.Resolved, candidates[0], heading, [], ByPath: false);
            }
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
