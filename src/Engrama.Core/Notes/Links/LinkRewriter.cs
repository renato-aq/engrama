using System.Text;

namespace Engrama.Core.Notes.Links;

/// <param name="Written">The link as it was written.</param>
/// <param name="Stored">The link as it is stored, by path.</param>
public sealed record RewrittenLink(string Written, string Stored);

/// <param name="Choices">Each candidate written as a stored link, ready to replace the ambiguous one.</param>
public sealed record AmbiguousLink(string Written, IReadOnlyList<NotePath> Candidates, IReadOnlyList<string> Choices);

/// <summary>
/// What happened to the links of a note when it was written (ADR-008, rule 14). Each list holds a link once,
/// however often it appears.
/// </summary>
public sealed record LinkReport(
    IReadOnlyList<RewrittenLink> Rewritten, IReadOnlyList<string> Unresolved, IReadOnlyList<AmbiguousLink> Ambiguous)
{
    public static LinkReport Empty { get; } = new([], [], []);

    public bool IsEmpty => Rewritten.Count == 0 && Unresolved.Count == 0 && Ambiguous.Count == 0;
}

public sealed record RewrittenBody(string Body, LinkReport Links);

/// <summary>
/// Rewrites the links of a body into their stored form, <c>[[path|shown text]]</c> (ADR-008, rules 9 to 12).
/// Only the links change, and writing the result again changes nothing.
/// </summary>
public static class LinkRewriter
{
    /// <param name="project">The project of the note being written.</param>
    public static RewrittenBody Rewrite(string body, string? project, LinkCatalog catalog)
    {
        var text = new StringBuilder(body.Length);
        var rewritten = new List<RewrittenLink>();
        var unresolved = new List<string>();
        var ambiguous = new List<AmbiguousLink>();
        var copied = 0;

        foreach (var link in WikiLink.Extract(body).Where(link => !link.IsInNote))
        {
            text.Append(body, copied, link.Start - copied);
            copied = link.Start + link.Length;

            var resolution = LinkResolution.Of(link, project, catalog);
            switch (resolution.Outcome)
            {
                case LinkOutcome.Resolved:
                    var stored = Stored(link, resolution.Target!, resolution.Heading);
                    text.Append(stored);
                    if (stored != link.Text && !rewritten.Exists(item => item.Written == link.Text))
                    {
                        rewritten.Add(new RewrittenLink(link.Text, stored));
                    }

                    break;
                case LinkOutcome.Ambiguous:
                    text.Append(link.Text);
                    if (!ambiguous.Exists(item => item.Written == link.Text))
                    {
                        ambiguous.Add(new AmbiguousLink(
                            link.Text,
                            [.. resolution.Candidates.Select(candidate => candidate.Path)],
                            [.. resolution.Candidates.Select(candidate => Stored(link, candidate, resolution.Heading))]));
                    }

                    break;
                default:
                    text.Append(link.Text);
                    if (!unresolved.Contains(link.Text))
                    {
                        unresolved.Add(link.Text);
                    }

                    break;
            }
        }

        text.Append(body, copied, body.Length - copied);
        return new RewrittenBody(text.ToString(), new LinkReport(rewritten, unresolved, ambiguous));
    }

    /// <summary>
    /// Whether writing the body again would change one of its links into a link to <paramref name="target"/>:
    /// the note was waiting for it (rule 15). A link that already has its stored form is not waiting.
    /// </summary>
    /// <param name="project">The project of the note that holds the body.</param>
    public static bool AwaitsNote(string body, string? project, NotePath target, LinkCatalog catalog) =>
        WikiLink.Extract(body)
            .Where(link => !link.IsInNote)
            .Select(link => (Link: link, Resolution: LinkResolution.Of(link, project, catalog)))
            .Any(item => item.Resolution.Outcome == LinkOutcome.Resolved
                && item.Resolution.Target!.Path == target
                && Stored(item.Link, item.Resolution.Target, item.Resolution.Heading) != item.Link.Text);

    /// <summary>
    /// The path without <c>.md</c>, relative to the root of the knowledge base (rule 9), with the <c>!</c> of an
    /// embed and the separator that the link needs.
    /// </summary>
    public static string Stored(WikiLink link, LinkCandidate target, string? heading) =>
        $"{(link.IsEmbed ? "!" : "")}[[{target.Path.Value[..^NotePath.Extension.Length]}{(heading is null ? "" : "#" + heading)}"
        + $"{link.Separator}{ShownText(link, target)}]]";

    // Rule 10: the shown text that was given or, without one, the title of the target, unless the title cannot
    // be written inside a link. Then it is the typed target.
    private static string ShownText(WikiLink link, LinkCandidate target) =>
        link.ShownText ?? (CanBeShown(target.Title, link.Separator) ? target.Title : link.Target);

    // Besides `]]` and line breaks, `[[` and a final `]` would make the stored link read back differently, and
    // with the `\|` separator of a table a `|` would split the cell. The typed target never holds a `|`.
    private static bool CanBeShown(string title, string separator) =>
        !(separator == "\\|" && title.Contains('|', StringComparison.Ordinal))
        && !title.Contains("]]", StringComparison.Ordinal)
        && !title.Contains("[[", StringComparison.Ordinal)
        && !title.EndsWith(']')
        && !title.Contains('\n', StringComparison.Ordinal)
        && !title.Contains('\r', StringComparison.Ordinal);
}
