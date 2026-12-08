using System.Security.Cryptography;
using System.Text;

namespace Engrama.Core.Notes;

/// <summary>
/// The content of a note file as it is in the repository.
/// </summary>
/// <param name="Revision">
/// Identifies this version of the content, so that an update can be refused when the note changed after
/// it was read (ADR-005).
/// </param>
public sealed record StoredNote(NotePath Path, string Content, string Revision)
{
    public static StoredNote Of(NotePath path, string content) => new(path, content, RevisionOf(content));

    public static string RevisionOf(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..16];
}
