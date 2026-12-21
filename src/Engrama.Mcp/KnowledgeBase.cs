using Engrama.Core.Notes;
using Engrama.Infrastructure.Git;

namespace Engrama.Mcp;

/// <summary>
/// Which knowledge base this server holds (ADR-009). Both values are optional: an unnamed base behaves as
/// before.
/// </summary>
/// <param name="Name">The configured name or, without one, the name recorded in the repository.</param>
/// <param name="Description">One line that says what belongs in the base.</param>
/// <param name="DefaultProjectKind">The kind of a new project when the assistant does not say; null when not set (ADR-010).</param>
internal sealed record KnowledgeBase(string? Name, string? Description, ProjectKind? DefaultProjectKind = null)
{
    public const int MaxDescriptionLength = 300;

    /// <summary>
    /// Throws with every problem at once when the configuration is not valid.
    /// </summary>
    /// <param name="notesPath">The folder of the repository, whose recorded name an unnamed server adopts.</param>
    public static KnowledgeBase From(IConfiguration configuration, string notesPath)
    {
        var section = configuration.GetSection("Engrama:Notes");
        var name = section["Name"]?.Trim();
        var description = section["Description"]?.Trim();
        var defaultKindText = section["DefaultProjectKind"]?.Trim();
        ProjectKind? defaultKind = null;
        var problems = new List<string>();

        if (string.IsNullOrEmpty(name))
        {
            name = BaseNameFile.Read(notesPath);
        }
        else if (!Slug.IsValid(name))
        {
            var suggestion = Slug.From(name);
            problems.Add(
                "Engrama:Notes:Name must be the name of the knowledge base: lowercase letters, digits and hyphens"
                + (suggestion.Length > 0 ? $", such as `{suggestion}`." : "."));
        }

        if (string.IsNullOrEmpty(description))
        {
            description = null;
        }
        else
        {
            if (description.Length > MaxDescriptionLength)
            {
                problems.Add($"Engrama:Notes:Description has {description.Length} characters. The maximum is {MaxDescriptionLength}.");
            }

            if (description.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029'))
            {
                problems.Add("Engrama:Notes:Description must be a single line without control characters.");
            }

            if (name is null)
            {
                problems.Add("Engrama:Notes:Description needs Engrama:Notes:Name, the name of the knowledge base it describes.");
            }
        }

        if (!string.IsNullOrEmpty(defaultKindText))
        {
            if (ProjectKinds.TryParse(defaultKindText, out var parsedKind))
            {
                defaultKind = parsedKind;
            }
            else
            {
                problems.Add($"Engrama:Notes:DefaultProjectKind must be one of: {ProjectKinds.Allowed}.");
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The knowledge base is not configured correctly:\n" + string.Join('\n', problems));
        }

        return new KnowledgeBase(name, description, defaultKind);
    }

    public string Title => Name is null ? "Engrama" : $"Engrama: {Name}";

    /// <summary>
    /// The first line of the server instructions, or null for an unnamed base.
    /// </summary>
    public string? Introduction =>
        Name is null
            ? null
            : $"This is the `{Name}` knowledge base{(Description is null ? "" : $": {Description.TrimEnd('.')}")}. "
                + "Save here only notes that belong to it. If a note does not belong here, do not save it: tell the user "
                + "that it belongs in another knowledge base.";
}
