using Engrama.Core.Notes.Links;
using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Search;

namespace Engrama.Core.Notes.UpdateNote;

public sealed record UpdateNoteCommand(string? Path, string? Content, string? Revision);

/// <summary>
/// Replaces the text of an existing note and commits it (ADR-005). The text is stored as received, so
/// fields of the front matter that Engrama does not know are kept, except that the links of the body are
/// stored by path (ADR-008). The repository is read once.
/// </summary>
public sealed class UpdateNoteHandler(INoteRepository notes, IRelatedNotes related)
{
    public async Task<Result<SavedNote>> HandleAsync(UpdateNoteCommand command, CancellationToken cancellationToken)
    {
        var problems = new List<string>();

        if (!NotePath.Parse(command.Path).TryGetValue(out var path, out var invalidPath))
        {
            problems.AddRange(invalidPath.Message.Split('\n'));
        }

        if (string.IsNullOrWhiteSpace(command.Revision))
        {
            problems.Add("`revision` is required: the revision returned by `read_note`.");
        }

        var content = command.Content ?? "";
        if (!NoteMarkdown.Parse(content).TryGetValue(out var note, out var invalidContent))
        {
            problems.AddRange(invalidContent.Message.Split('\n'));
        }
        else if (note.Body.Length > SaveNoteHandler.MaxBodyLength)
        {
            problems.Add($"The body has {note.Body.Length} characters. The maximum is {SaveNoteHandler.MaxBodyLength}. Split it into several notes.");
        }

        if (path is not null && note is not null && ProblemOfWikiCategory(path, note.Metadata) is { } wrongCategory)
        {
            problems.Add(wrongCategory);
        }

        if (problems.Count > 0)
        {
            return Failure.Invalid(problems);
        }

        var scanned = await NoteScanner.ScanAsync(notes, cancellationToken);
        var current = scanned.FirstOrDefault(scannedNote => scannedNote.Path == path);

        // The scan skips what it cannot read, so the repository says why.
        if (current is null)
        {
            var read = await notes.ReadAsync(path!, cancellationToken);
            if (!read.TryGetValue(out var found, out var readFailure))
            {
                return readFailure.Kind == FailureKind.NotFound ? NotFound(path!) : readFailure;
            }

            current = new ScannedNote(found, NoteMarkdown.Parse(found.Content).TryGetValue(out var parsed, out _) ? parsed : null);
        }

        // Notes written by hand may have no valid front matter yet. Then there is nothing to keep.
        if (current.Note is { } previous)
        {
            CheckUnchanged(previous.Metadata, note!.Metadata, problems);
            if (problems.Count > 0)
            {
                return Failure.Invalid(problems);
            }
        }

        // Only the body is rewritten: the front matter stays as received, byte for byte.
        var metadata = note!.Metadata;
        var catalog = new LinkCatalog([.. scanned.Select(LinkCandidate.Of), new LinkCandidate(path!, metadata.Title, metadata.Project)]);
        // The content was parsed above, so it has front matter; without an offset it is stored as received.
        var bodyStart = NoteMarkdown.BodyOffset(content);
        var body = bodyStart < 0
            ? new RewrittenBody("", LinkReport.Empty)
            : LinkRewriter.Rewrite(content[bodyStart..], metadata.Project, catalog);

        if (bodyStart >= 0)
        {
            var added = body.Body.Length - (content.Length - bodyStart);
            if (SaveNoteHandler.TooLong("The body", note.Body.Length, note.Body.Length + added) is { } tooLong)
            {
                return tooLong;
            }

            content = content[..bodyStart] + body.Body;
        }

        var updated = await notes.UpdateAsync(path!, content, command.Revision!.Trim(), metadata.Title, cancellationToken);
        if (!updated.TryGetValue(out var stored, out var failure))
        {
            return failure.Kind switch
            {
                FailureKind.Conflict => Stale(path!),
                FailureKind.NotFound => NotFound(path!),
                _ => failure,
            };
        }

        // A new title may be the one that other notes were waiting for (rule 15). An unchanged one is not news.
        var waiting = LinkKey.Of(current.Title) == LinkKey.Of(metadata.Title)
            ? []
            : SavedNote.WaitingFor(path!, scanned, catalog);

        // The suggestions depend only on the words of the title and the tags, so they are shown again only when
        // those words changed, or when the note had no valid front matter before: otherwise every edit would
        // repeat them. Reordered tags or a change of case or accents change no word.
        var previousMetadata = current.Note?.Metadata;
        var queryChanged = previousMetadata is null || !QueryWords(previousMetadata).SetEquals(QueryWords(metadata));
        var relatedNotes = queryChanged
            ? await RelatedNotesFinder.FindAsync(related, path!, metadata, bodyStart < 0 ? content : body.Body, scanned, cancellationToken)
            : new RelatedNotesResult([], null);

        return new SavedNote(stored.Path, stored.Revision, body.Links, waiting, relatedNotes.Notes, relatedNotes.Failure);
    }

    private static HashSet<string> QueryWords(NoteMetadata metadata) =>
        [.. Keywords.Terms($"{metadata.Title} {string.Join(' ', metadata.Tags)}")];

    // Only the new text counts, so a page written by hand with the wrong tag, or with invalid front matter, can
    // be corrected (ADR-013, rule 10). Wiki pages elsewhere have no category to keep (rule 11).
    private static string? ProblemOfWikiCategory(NotePath path, NoteMetadata metadata)
    {
        if (metadata.Type != NoteType.Wiki || WikiCategories.OfPage(path) is not { } expected)
        {
            return null;
        }

        var found = WikiCategories.In(metadata.Tags);
        if (found is [var only] && only == expected)
        {
            return null;
        }

        var others = string.Join(", ", found.Where(category => category != expected).Select(category => $"`{category.Tag}`"));
        var fix = (others.Length > 0, found.Contains(expected)) switch
        {
            (false, _) => $"add `{expected.Tag}`",
            (true, true) => $"keep `{expected.Tag}` and remove {others}",
            (true, false) => $"use `{expected.Tag}` instead of {others}",
        };

        return $"`tags` must have `{expected.Tag}` as the only wiki category: {fix}. The folder of the page, "
            + $"`{expected.Folder}/`, decides its category, and Engrama does not move notes.";
    }

    // The path follows from the type, the project and the plan, and moving notes is not supported yet.
    private static void CheckUnchanged(NoteMetadata previous, NoteMetadata next, List<string> problems)
    {
        if (next.Created != previous.Created)
        {
            problems.Add($"`created` must stay `{previous.Created:yyyy-MM-dd}`.");
        }

        if (next.Type != previous.Type)
        {
            problems.Add($"`type` must stay `{NoteTypes.NameOf(previous.Type)}`, because the folder of the note depends on it.");
        }

        if (next.Project != previous.Project)
        {
            problems.Add(previous.Project is null
                ? "`project` must stay empty, because the folder of the note depends on it."
                : $"`project` must stay `{previous.Project}`, because the folder of the note depends on it.");
        }

        if (next.Plan != previous.Plan)
        {
            problems.Add(previous.Plan is null
                ? "`plan` must stay empty, because the folder of the note depends on it."
                : $"`plan` must stay `{previous.Plan}`, because the folder of the note depends on it.");
        }

        // The kind may change, since no folder depends on it, but not disappear: the project would turn
        // software silently, even in a base whose default is goal (ADR-010, rule 8).
        if (previous.Kind is { } kind && next.Kind is null)
        {
            problems.Add(
                $"`kind` must stay in the front matter of a project overview: keep `kind: {ProjectKinds.NameOf(kind)}`, "
                + $"or write another kind ({ProjectKinds.Allowed}) to change it.");
        }
    }

    private static Failure NotFound(NotePath path) =>
        new(
            FailureKind.NotFound,
            $"There is no note at `{path}`. Create it with `save_note`, or find the right path with `list_notes` or `search_notes`.");

    private static Failure Stale(NotePath path) =>
        new(
            FailureKind.Conflict,
            $"The note at `{path}` changed after you read it, so nothing was saved. Read it again with `read_note`, "
            + "apply your changes to the current text and call `update_note` with the new revision.");
}
