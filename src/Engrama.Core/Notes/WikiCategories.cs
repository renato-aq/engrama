namespace Engrama.Core.Notes;

/// <summary>
/// The category of a page of the wiki: the tag that names it and the folder, at the root, that holds its subjects.
/// </summary>
public sealed record WikiCategory(string Tag, string Folder);

/// <summary>
/// The five categories of the wiki (ADR-013, rule 3). Tags and folders are in Portuguese, the language of the
/// user's notes.
/// </summary>
public static class WikiCategories
{
    public static IReadOnlyList<WikiCategory> All { get; } =
    [
        new("conceito", "conceitos"),
        new("pessoa", "pessoas"),
        new("empresa", "empresas"),
        new("ferramenta", "ferramentas"),
        new("processo", "processos"),
    ];

    /// <summary>
    /// The categories among the tags of a note, which are normalized as in <see cref="NoteMetadata.Tags"/>.
    /// </summary>
    public static IReadOnlyList<WikiCategory> In(IEnumerable<string> tags) =>
        [.. All.Where(category => tags.Contains(category.Tag, StringComparer.Ordinal))];

    /// <summary>
    /// The category whose folder holds the page at <paramref name="path"/>, or null when the path is not
    /// the overview of a subject: <c>&lt;category&gt;/&lt;subject&gt;/overview-&lt;subject&gt;.md</c>, or
    /// <c>overview.md</c> in the same folder (ADR-014, rule 5).
    /// </summary>
    public static WikiCategory? OfPage(NotePath path) =>
        path.Value.Split('/') is [var folder, var subject, var file] && NoteLayout.IsOverview(subject, file)
            ? All.FirstOrDefault(category => category.Folder == folder)
            : null;
}
