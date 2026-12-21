using Engrama.Core.Notes;

namespace Engrama.Infrastructure.Git;

/// <summary>
/// The committed file that records which knowledge base a repository belongs to (ADR-009). Its name starts
/// with a dot and does not end in <c>.md</c>, so no note tool can list, read or write it.
/// </summary>
public static class BaseNameFile
{
    public const string FileName = ".engrama.yml";

    private const string Field = "base:";

    /// <summary>
    /// The recorded name, or null when the repository has no such file. Throws when the file was changed by
    /// hand into something that is not one valid name.
    /// </summary>
    public static string? Read(string root)
    {
        var file = Path.Combine(root, FileName);
        var info = new FileInfo(file);

        if (info.LinkTarget is not null)
        {
            throw Malformed(file, "is a symbolic link");
        }

        return info.Exists ? Parse(File.ReadAllText(file), file) : null;
    }

    /// <summary>
    /// The name in the content of the file. Throws when it is not one valid name.
    /// </summary>
    /// <param name="source">Where the content comes from, for the message.</param>
    public static string Parse(string content, string source)
    {
        var lines = content.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToList();

        if (lines is [var line] && line.StartsWith(Field, StringComparison.Ordinal))
        {
            var name = line[Field.Length..].Trim();
            if (Slug.IsValid(name))
            {
                return name;
            }
        }

        throw Malformed(source, "does not hold exactly one line `base: <name>`, with a name made of lowercase letters, digits and hyphens");
    }

    public static string Content(string name) =>
        $"# The knowledge base of this repository (ADR-009). Engrama checks it at startup.\n{Field} {name}\n";

    private static InvalidOperationException Malformed(string source, string problem) =>
        new($"{source} {problem}. It was changed by hand: fix it, restore it with `git checkout HEAD -- {FileName}` "
            + "if it is committed, or delete it so that a named server records the name again.");
}
