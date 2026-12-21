using Engrama.Core.Notes.Links;
using Engrama.Core.Notes.Related;

namespace Engrama.Core.Notes.SaveNote;

/// <param name="Kind">Only for a project: its kind. Without it, the default of the base (ADR-010).</param>
public sealed record SaveNoteCommand(
    string? Title, string? Type, string? Body, IReadOnlyList<string>? Tags, string? Project, string? Plan = null, string? Kind = null);

/// <param name="Revision">The revision of the stored content, links rewritten.</param>
/// <param name="Links">What happened to the links of the note (ADR-008, rule 14).</param>
/// <param name="Waiting">Other notes with links that writing them again would point to this note (rule 15).</param>
/// <param name="Related">Existing notes most like this one, that it does not link to yet (ADR-008).</param>
/// <param name="RelatedFailure">Why the related notes could not be found, for the log. The write succeeded.</param>
public sealed record SavedNote(
    NotePath Path,
    string Revision,
    LinkReport Links,
    IReadOnlyList<NotePath> Waiting,
    IReadOnlyList<RelatedNote> Related,
    Exception? RelatedFailure = null)
{
    /// <summary>
    /// The notes, other than <paramref name="self"/>, with a link that now resolves to it, each with its own
    /// project, and that is not yet in its stored form.
    /// </summary>
    /// <param name="catalog">The notes, the one just written included.</param>
    public static IReadOnlyList<NotePath> WaitingFor(NotePath self, IReadOnlyList<ScannedNote> scanned, LinkCatalog catalog) =>
    [
        .. scanned
            .Where(note => note.Path != self)
            .Where(note => LinkRewriter.AwaitsNote(note.Body, note.Note?.Metadata.Project, self, catalog))
            .Select(note => note.Path),
    ];
}

/// <summary>
/// Creates a note in the folder of its type and project, and commits it (ADR-005). A spec goes inside the
/// folder of its plan (ADR-007). Links are stored by path (ADR-008). The repository is read once.
/// </summary>
/// <param name="defaults">What the base gives a new project without a kind; the standard defaults when absent.</param>
public sealed class SaveNoteHandler(INoteRepository notes, TimeProvider time, IRelatedNotes related, NoteDefaults? defaults = null)
{
    public const int MaxBodyLength = 100_000;

    public async Task<Result<SavedNote>> HandleAsync(SaveNoteCommand command, CancellationToken cancellationToken)
    {
        if (!Validate(command).TryGetValue(out var note, out var invalid))
        {
            return invalid;
        }

        var metadata = note.Metadata;
        var scanned = await NoteScanner.ScanAsync(notes, cancellationToken);
        var paths = scanned.Select(scannedNote => scannedNote.Path).ToList();

        if (metadata.Type != NoteType.Project && metadata.Project is not null)
        {
            var projects = paths.Select(NoteLayout.ProjectOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
            if (!projects.Contains(metadata.Project!))
            {
                return ProjectNotFound(metadata.Project!, projects);
            }
        }

        if (metadata.Type == NoteType.Spec)
        {
            var plans = NoteLayout.PlansIn(paths, metadata.Project).ToHashSet(StringComparer.Ordinal);
            if (!plans.Contains(metadata.Plan!))
            {
                return PlanNotFound(metadata.Plan!, metadata.Project, plans);
            }
        }

        // The new note is a candidate too, so that it can link to itself.
        var path = NoteLayout.PathFor(metadata);
        var self = new LinkCandidate(path, metadata.Title, metadata.Project);
        var catalog = new LinkCatalog([.. scanned.Select(LinkCandidate.Of), self]);
        var body = LinkRewriter.Rewrite(note.Body, metadata.Project, catalog);

        // The limit holds for what is stored, so that the note can always be written again with its own text.
        if (TooLong("`body`", note.Body.Length, body.Body.Length) is { } tooLong)
        {
            return tooLong;
        }

        var created = await notes.CreateAsync(
            path, NoteMarkdown.Write(note with { Body = body.Body }), metadata.Title, cancellationToken);

        if (!created.TryGetValue(out var stored, out var failure))
        {
            return failure.Kind == FailureKind.Conflict ? TitleTaken(path) : failure;
        }

        var relatedNotes = await RelatedNotesFinder.FindAsync(related, stored.Path, metadata, body.Body, scanned, cancellationToken);

        return new SavedNote(
            stored.Path, stored.Revision, body.Links, SavedNote.WaitingFor(path, scanned, catalog), relatedNotes.Notes, relatedNotes.Failure);
    }

    /// <summary>
    /// The failure when the body with its links stored by path is over the limit, or null. The body as sent
    /// was checked before, so this only happens when the stored links pushed it over.
    /// </summary>
    /// <param name="what">How the message names the body.</param>
    public static Failure? TooLong(string what, int sentLength, int storedLength) =>
        storedLength <= MaxBodyLength
            ? null
            : Failure.Invalid(
            [
                $"{what} has {storedLength} characters once its links are stored by path, which add "
                + $"{storedLength - sentLength} characters. The maximum is {MaxBodyLength}. Split it into several notes.",
            ]);

    private Result<Note> Validate(SaveNoteCommand command)
    {
        var problems = new List<string>();
        var title = command.Title?.Trim() ?? "";
        var project = command.Project;

        if (title.Length > 0 && Slug.From(title).Length == 0)
        {
            problems.Add("`title` must contain Latin letters or digits, which name the file of the note.");
        }

        // A note of type project creates the project, named after its title.
        if (command.Type?.Trim() == NoteTypes.NameOf(NoteType.Project))
        {
            var slug = Slug.From(title);
            if (!string.IsNullOrWhiteSpace(project) && project.Trim() != slug)
            {
                problems.Add($"A note of type `project` creates the project `{slug}` from its title. Omit `project`.");
            }

            project = slug.Length > 0 ? slug : null;
        }

        if (string.IsNullOrWhiteSpace(command.Body))
        {
            problems.Add("`body` is required: the content of the note in Markdown, without front matter.");
        }
        else if (command.Body.Length > MaxBodyLength)
        {
            problems.Add($"`body` has {command.Body.Length} characters. The maximum is {MaxBodyLength}. Split it into several notes.");
        }

        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        // A project always has its kind written, so that the file says what it is wherever it is read.
        var kind = command.Type?.Trim() == NoteTypes.NameOf(NoteType.Project) && string.IsNullOrWhiteSpace(command.Kind)
            ? ProjectKinds.NameOf((defaults ?? NoteDefaults.Standard).ProjectKind)
            : command.Kind;
        var metadata = NoteMetadata.Create(title, command.Type, command.Tags, project, command.Plan, today, kind);

        if (!metadata.TryGetValue(out var value, out var failure))
        {
            problems.InsertRange(0, failure.Message.Split('\n'));
        }

        return problems.Count > 0 ? Failure.Invalid(problems) : new Note(value!, command.Body!);
    }

    private static Failure ProjectNotFound(string project, HashSet<string> projects)
    {
        var existing = projects.Count == 0
            ? "There are no projects yet."
            : "The existing projects are: " + string.Join(", ", projects.Order(StringComparer.Ordinal).Select(name => $"`{name}`")) + ".";

        return new Failure(
            FailureKind.NotFound,
            $"The project `{project}` does not exist. {existing} Use one of them, omit `project` for general "
            + "knowledge, or create the project first by saving a note of type `project` whose title is the name "
            + "of the project.");
    }

    private static Failure PlanNotFound(string plan, string? project, HashSet<string> plans)
    {
        var scope = project is null ? "without a project" : $"of the project `{project}`";
        var where = project is null ? "without a project" : $"in the project `{project}`";
        var create = project is null
            ? "create the plan first by saving a note of type `plan` without `project`"
            : $"create the plan first by saving a note of type `plan` with the project `{project}`";
        var next = plans.Count == 0
            ? $"There are no plans {scope} yet. To add specs, {create}."
            : $"The existing plans {scope} are: "
                + string.Join(", ", plans.Order(StringComparer.Ordinal).Select(name => $"`{name}`"))
                + $". Use one of them, or {create}.";

        return new Failure(
            FailureKind.NotFound,
            $"The plan `{plan}` does not exist {where}. {next} The folder name of a plan is in the path returned "
            + $"when it was saved, such as `{NoteLayout.PlanPathFor(project, "<plan>")}`.");
    }

    private static Failure TitleTaken(NotePath path) =>
        new(
            FailureKind.Conflict,
            $"A note already exists at `{path}`. Nothing was saved. If it is about the same subject, read it with "
            + "`read_note`, merge the new content into it and save the complete text with `update_note` and the "
            + "revision you read. If the subject is different, use a more specific title. For recurring notes, "
            + "such as weekly meetings, put the date in the title.");
}
