using System.ComponentModel;
using System.Globalization;
using System.Text;
using Engrama.Core.Notes;
using Engrama.Core.Notes.ListNotes;
using Engrama.Core.Notes.ReadNote;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Notes.SearchNotes;
using Engrama.Core.Notes.UpdateNote;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Engrama.Mcp.Tools;

[McpServerToolType]
internal sealed partial class NoteTools(ToolResults results, ILogger<NoteTools> logger)
{
    [McpServerTool(Name = "save_note", Title = "Save a note", Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        """
        Creates a note in the user's knowledge base and commits it to Git. The note goes to the folder of its
        type, inside the folder of its project when it has one; the place of a wiki page is explained below.
        Fails without saving when a note with the same title already exists there: then read it, merge, and
        call update_note.
        The result also suggests related notes that may be worth linking.
        For a plan of work made of several specs, save the plan first as a note of type plan, then each spec
        as its own note of type spec, with plan set to the folder name of the plan and the same project. Start
        the title of each spec with a number, such as "001 Create the DbContext", so that the specs sort in
        order. Never put several specs in one note.
        A wiki page is about one subject, its title, and goes to <category>/<subject>/overview-<subject>.md.
        It has exactly one of these tags, in Portuguese whatever the language of the note, which decides the folder:
        conceito (technical concepts, conceitos/), pessoa (people, pessoas/), empresa (companies, empresas/),
        ferramenta (tools, ferramentas/) or processo (processes, processos/). Its sections are Summary, What
        we know, Related notes and Open questions. Adding its entry to wiki.md is part of saving a new page.
        wiki.md is the main page of the wiki. To create it, only when the user asks, use the title "Wiki" and
        none of those tags. A project has no wiki page: wiki.md links to its overview by path, such as
        [[projects/acme/billing/overview-billing|Billing]].
        About a person, a wiki page holds only the name and the context of that person in the user's life,
        such as "intern on the payments team": never contact details, documents or sensitive matters.
        """)]
    public Task<CallToolResult> SaveNoteAsync(
        SaveNoteHandler handler,
        [Description("A short, specific title. It names the file, so recurring notes need the date in it.")]
        string title,
        [Description("One of: adr, runbook, incident, snippet, meeting, study, reference, note, wiki, project, plan, spec. Choose it with the server instructions, which say when to use each type; note is the last resort, only when no other type fits. A project note creates a project named after its title, of the kind given by kind. A plan note creates a plan named after its title, and a spec note belongs to a plan.")]
        string type,
        [Description("The content in Markdown, without front matter or a top-level title. Follow the suggested sections of the type. Link the notes it mentions with [[Note title]]: Engrama stores each link by path, as [[path|Note title]].")]
        string body,
        [Description("Lowercase keywords, such as kubernetes or security.")]
        string[]? tags = null,
        [Description("The folder name of an existing project, for notes that only make sense in that project. Omit it for wiki pages and for knowledge that is useful in any project.")]
        string? project = null,
        [Description("Only for type spec, and then required: the folder name of an existing plan in the same project, or without a project when project is omitted. It is in the path returned when the plan was saved, such as migrate-to-ef-core for plans/migrate-to-ef-core/plan.md or projects/dirf/plans/migrate-to-ef-core/plan.md.")]
        string? plan = null,
        [Description("Only for type project: software, or goal for a project that is not software, such as a personal goal. Without it, the default of the knowledge base.")]
        string? kind = null,
        [Description("Only for type project, to create it inside a group: a folder that keeps related projects together, such as the systems of one company. Lowercase letters, digits and hyphens, such as acme for projects/acme/billing. A group that does not exist is created. Omit it for a project without a group. Other notes only name their project, never the group.")]
        string? group = null,
        CancellationToken cancellationToken = default)
    {
        return results.RunAsync(
            "save_note",
            () => handler.HandleAsync(new SaveNoteCommand(title, type, body, tags, project, plan, kind, group), cancellationToken),
            saved => Describe($"Saved the note at `{saved.Path}`. Revision: `{saved.Revision}`.", Logged(saved)));
    }

    [McpServerTool(Name = "read_note", Title = "Read a note", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        """
        Returns a header, a blank line, then the complete text of the note, front matter included. The header
        holds the path, the revision and the notes that link to this one. The note is everything after the
        first blank line: pass only that and the revision to update_note to change the note.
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
            Describe);
    }

    [McpServerTool(Name = "update_note", Title = "Update a note", Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description(
        """
        Replaces the complete text of an existing note and commits it. The previous version stays in the Git
        history. Call read_note first: the revision must be the one it returned, so that changes made in the
        meantime are not lost. Keep everything worth keeping from the current text. When the title or tags
        change, the result suggests related notes again. The category of a wiki page does not change: at
        <category>/<subject>/overview-<subject>.md, its only category tag is the one of its folder.
        """)]
    public Task<CallToolResult> UpdateNoteAsync(
        UpdateNoteHandler handler,
        [Description("The path of the note, as returned by read_note.")]
        string path,
        [Description("The complete new text, front matter included. Keep the path, type, project, plan and created date. The title, tags and the kind of a project may change. Keep stored links such as [[path|Note title]] as they are; new links may be written by title.")]
        string content,
        [Description("The revision returned by read_note.")]
        string revision,
        CancellationToken cancellationToken = default)
    {
        return results.RunAsync(
            "update_note",
            () => handler.HandleAsync(new UpdateNoteCommand(path, content, revision), cancellationToken),
            saved => Describe($"Updated the note at `{saved.Path}`. Revision: `{saved.Revision}`.", Logged(saved)));
    }

    [McpServerTool(Name = "list_notes", Title = "List notes", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        """
        Lists notes in path order, with their title, type, created date and tags. All filters are optional and
        combined. Use search_notes to find notes about a subject.
        """)]
    public Task<CallToolResult> ListNotesAsync(
        ListNotesHandler handler,
        [Description("Only notes inside this folder, such as runbooks or projects/payments-gateway. For a group of projects, projects/<group> lists the notes of all its projects.")]
        string? folder = null,
        [Description("Only notes of this type: adr, runbook, incident, snippet, meeting, study, reference, note, wiki, project, plan or spec.")]
        string? type = null,
        [Description("Only notes with this tag.")]
        string? tag = null,
        [Description("Only notes of this project, by folder name.")]
        string? project = null,
        [Description("Only the plan with this folder name and its specs. Combine it with project to choose the plan of one project.")]
        string? plan = null,
        [Description("Only the notes of the projects of this kind, overviews included: software or goal. With type project, it lists the projects of that kind.")]
        string? kind = null,
        [Description("The maximum number of notes to return, from 1 to 500. The default is 100.")]
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        return results.RunAsync(
            "list_notes",
            () => handler.HandleAsync(new ListNotesQuery(folder, type, tag, project, limit, plan, kind), cancellationToken),
            Describe);
    }

    [McpServerTool(Name = "search_notes", Title = "Search notes", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        """
        Searches the user's notes by keywords, ignoring case and accents. Notes that contain more of the words
        come first, and matches in the title and tags weigh more. Returns the path of each note, to cite it and
        to read it with read_note. Use specific words: names, technologies, error messages.
        """)]
    public Task<CallToolResult> SearchNotesAsync(
        SearchNotesHandler handler,
        [Description("Words to look for, such as \"certificate rotation kubernetes\".")]
        string query,
        [Description("Only notes of this type: adr, runbook, incident, snippet, meeting, study, reference, note, wiki, project, plan or spec.")]
        string? type = null,
        [Description("Only notes with this tag.")]
        string? tag = null,
        [Description("Only notes of this project, by folder name.")]
        string? project = null,
        [Description("Only the plan with this folder name and its specs. Combine it with project to choose the plan of one project.")]
        string? plan = null,
        [Description("The maximum number of notes to return, from 1 to 50. The default is 10.")]
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        return results.RunAsync(
            "search_notes",
            () => handler.HandleAsync(new SearchNotesQuery(query, type, tag, project, limit, plan), cancellationToken),
            Describe);
    }

    private static string Describe(SearchResults results)
    {
        if (results.Total == 0)
        {
            return "No notes match. Try other words, synonyms or fewer filters, or browse with list_notes.";
        }

        var text = new StringBuilder();
        text.AppendLine(results.Total == 1 ? "1 note matches." : string.Create(CultureInfo.InvariantCulture, $"{results.Total} notes match."));
        if (results.Hits.Count < results.Total)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Showing the best {results.Hits.Count}.");
        }

        foreach (var (hit, rank) in results.Hits.Select((hit, index) => (hit, index + 1)))
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"{rank}. {Line(hit.Note)[2..]}");
            text.AppendLine(CultureInfo.InvariantCulture, $"   Matches {hit.MatchedTerms} of {results.Terms} words: {hit.Snippet}");
        }

        return text.ToString().TrimEnd();
    }

    // The note is written; a failed search for related notes only leaves them out of the result (spec 005), and
    // the log keeps the cause, so that a similarity that keeps failing does not look like "nothing is related".
    private SavedNote Logged(SavedNote saved)
    {
        if (saved.RelatedFailure is { } failure)
        {
            LogRelatedFailure(failure, saved.Path.Value);
        }

        return saved;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The related notes of {Path} could not be found.")]
    private partial void LogRelatedFailure(Exception exception, string path);

    // The backlinks are header lines, before the first blank line, so that the rule "the note is everything after
    // the first blank line" keeps them out of what is passed to update_note. Titles hold no line break.
    private static string Describe(ReadNoteResult read)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Path: {read.Note.Path}\nRevision: {read.Note.Revision}\n");

        if (!read.BacklinksListed)
        {
            text.Append("Backlinks: could not be listed, because another note of the knowledge base could not be read. Not part of the note.\n");
        }
        else if (read.TotalBacklinks > 0)
        {
            var count = read.TotalBacklinks == 1 ? "1 note links" : string.Create(CultureInfo.InvariantCulture, $"{read.TotalBacklinks} notes link");
            var shown = read.Backlinks.Count < read.TotalBacklinks
                ? string.Create(CultureInfo.InvariantCulture, $" The first {read.Backlinks.Count}:")
                : "";
            text.Append(CultureInfo.InvariantCulture, $"Backlinks: {count} here. Not part of the note.{shown}\n");
            foreach (var backlink in read.Backlinks)
            {
                text.Append(CultureInfo.InvariantCulture, $"- {backlink.Path} | {backlink.Title}\n");
            }
        }

        return text.Append('\n').Append(read.Note.Content).ToString();
    }

    // Only what there is to say (ADR-008, rule 14): the result of a note without links is one line.
    private static string Describe(string summary, SavedNote saved)
    {
        var text = new StringBuilder(summary);
        var links = saved.Links;

        // First, because a typo in the group is easier to undo before more notes are saved (ADR-012, rule 14).
        if (saved.NewGroup is { } group)
        {
            var existing = group.Existing.Count == 0
                ? "There were no groups before it."
                : $"The groups that already existed are: {string.Join(", ", group.Existing.Select(name => $"`{name}`"))}.";
            text.Append(
                CultureInfo.InvariantCulture,
                $"\n\nThe group `{group.Name}` is new, created with this project. {existing} Tell the user, so that a typo is noticed: Engrama cannot move a project to another group, so the user would have to move its folder by hand.");
        }

        if (links.Rewritten.Count > 0)
        {
            text.Append("\n\nLinks stored by path, so the saved text differs from what you sent:");
            foreach (var link in links.Rewritten)
            {
                text.Append(CultureInfo.InvariantCulture, $"\n- {link.Written} is stored as {link.Stored}");
            }
        }

        if (links.Unresolved.Count > 0)
        {
            text.Append("\n\nUnresolved links, kept as written. Create the missing note, or correct the title or path, then write this note again:");
            foreach (var link in links.Unresolved)
            {
                text.Append(CultureInfo.InvariantCulture, $"\n- {link}");
            }
        }

        if (links.Ambiguous.Count > 0)
        {
            text.Append("\n\nAmbiguous links, kept as written because several notes have that title. Write each one by path instead, choosing one of:");
            foreach (var link in links.Ambiguous)
            {
                text.Append(CultureInfo.InvariantCulture, $"\n- {link.Written}: {string.Join(" or ", link.Choices)}");
            }
        }

        if (saved.Waiting.Count > 0)
        {
            text.Append("\n\nNotes with links that were waiting for this note. Write each one again with read_note and update_note to resolve them:");
            foreach (var path in saved.Waiting)
            {
                text.Append(CultureInfo.InvariantCulture, $"\n- {path}");
            }
        }

        // Only the assistant can write the entry: the server never edits `wiki.md` on its own (ADR-013, rule 15).
        if (saved.MissingWikiEntry is { } entry)
        {
            text.Append(entry.Link is { } link
                ? $"\n\nNo link in `{NoteLayout.WikiFile}`, the main page of the wiki, leads to this page. Add this one with read_note and update_note, as part of saving the page, without waiting for another request:\n- {link}"
                : $"\n\nThe wiki has no main page, `{NoteLayout.WikiFile}`, to link to this page. Tell the user, and do not create `{NoteLayout.WikiFile}` unless the user asks.");
        }

        // Last, after the link reports (spec 005).
        if (saved.Related.Count > 0)
        {
            text.Append("\n\nNotes that may be related, best match first. Add [[Title]] links to them with update_note only where the relation is real, not for every suggestion:");
            foreach (var note in saved.Related)
            {
                text.Append(CultureInfo.InvariantCulture, $"\n- {note.Path} | {note.Title}");
            }
        }

        return text.ToString();
    }

    private static string Describe(NoteList list)
    {
        if (list.Total == 0)
        {
            return "No notes match.";
        }

        var text = new StringBuilder();
        text.AppendLine(list.Total == 1 ? "1 note matches." : string.Create(CultureInfo.InvariantCulture, $"{list.Total} notes match."));
        if (list.Notes.Count < list.Total)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Showing the first {list.Notes.Count}. Add filters or raise the limit to see the rest.");
        }

        text.AppendLine();
        foreach (var note in list.Notes)
        {
            text.AppendLine(Line(note));
        }

        return text.ToString().TrimEnd();
    }

    private static string Line(ScannedNote note)
    {
        if (note.Note is not { Metadata: var metadata })
        {
            return $"- {note.Path} | {note.Title} | no valid front matter";
        }

        var tags = metadata.Tags.Count > 0 ? $" | tags: {string.Join(", ", metadata.Tags)}" : "";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"- {note.Path} | {metadata.Title} | {NoteTypes.NameOf(metadata.Type)} | {metadata.Created:yyyy-MM-dd}{tags}");
    }
}
