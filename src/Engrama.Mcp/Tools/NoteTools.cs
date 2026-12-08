using System.ComponentModel;
using Engrama.Core.Notes.ReadNote;
using Engrama.Core.Notes.SaveNote;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Engrama.Mcp.Tools;

[McpServerToolType]
internal sealed class NoteTools(ToolResults results)
{
    [McpServerTool(Name = "save_note", Title = "Save a note", Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        """
        Creates a note in the user's knowledge base and commits it to Git. The note goes to the folder of its
        type, inside the folder of its project when it has one. Fails without saving when a note with the same
        title already exists: then read it, merge, and call update_note.
        """)]
    public Task<CallToolResult> SaveNoteAsync(
        SaveNoteHandler handler,
        [Description("A short, specific title. It names the file, so recurring notes need the date in it.")]
        string title,
        [Description("One of: adr, runbook, incident, snippet, meeting, study, note, project. A project note creates a project named after its title.")]
        string type,
        [Description("The content in Markdown, without front matter or a top-level title. Follow the suggested sections of the type.")]
        string body,
        [Description("Lowercase keywords, such as kubernetes or security.")]
        string[]? tags = null,
        [Description("The folder name of an existing project, for notes that only make sense in that project. Omit it for knowledge that is useful in any project.")]
        string? project = null,
        CancellationToken cancellationToken = default)
    {
        return results.RunAsync(
            "save_note",
            () => handler.HandleAsync(new SaveNoteCommand(title, type, body, tags, project), cancellationToken),
            saved => $"Saved the note at `{saved.Path}`. Revision: `{saved.Revision}`.");
    }

    [McpServerTool(Name = "read_note", Title = "Read a note", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        """
        Returns the complete text of a note, front matter included, with its revision. Pass the revision to
        update_note to change the note.
        """)]
    public Task<CallToolResult> ReadNoteAsync(
        ReadNoteHandler handler,
        [Description("The path of the note, relative to the knowledge base, such as runbooks/restoring-a-backup.md.")]
        string path,
        CancellationToken cancellationToken = default)
    {
        return results.RunAsync(
            "read_note",
            () => handler.HandleAsync(path, cancellationToken),
            note => $"Path: {note.Path}\nRevision: {note.Revision}\n\n{note.Content}");
    }
}
