using Engrama.Core.Notes.Links;
using Engrama.Core.Notes.Related;

namespace Engrama.Core.Notes.SaveNote;

/// <param name="Kind">Only for a project: its kind. Without it, the default of the base (ADR-010).</param>
/// <param name="Group">Only to create a project: the group whose folder holds it (ADR-012, rule 11).</param>
public sealed record SaveNoteCommand(
    string? Title,
    string? Type,
    string? Body,
    IReadOnlyList<string>? Tags,
    string? Project,
    string? Plan = null,
    string? Kind = null,
    string? Group = null);

/// <summary>
/// A group that was created by its first project.
/// </summary>
/// <param name="Existing">The groups that already existed, in alphabetical order, so that the user notices a typo.</param>
public sealed record NewGroup(string Name, IReadOnlyList<string> Existing);

/// <summary>
/// A new wiki page that no link in <c>wiki.md</c> leads to (ADR-013, rules 13 and 14).
/// </summary>
/// <param name="Link">The link to add to <c>wiki.md</c>, by path, or null when there is no <c>wiki.md</c>.</param>
public sealed record MissingWikiEntry(string? Link);

/// <param name="Revision">The revision of the stored content, links rewritten.</param>
/// <param name="Links">What happened to the links of the note (ADR-008, rule 14).</param>
/// <param name="Waiting">Other notes with links that writing them again would point to this note (rule 15).</param>
/// <param name="Related">Existing notes most like this one, that it does not link to yet (ADR-008).</param>
/// <param name="RelatedFailure">Why the related notes could not be found, for the log. The write succeeded.</param>
/// <param name="NewGroup">The group that the note created, or null (ADR-012, rule 14).</param>
/// <param name="MissingWikiEntry">Set when the note is a new wiki page and there is something to say about its entry in <c>wiki.md</c>.</param>
public sealed record SavedNote(
    NotePath Path,
    string Revision,
    LinkReport Links,
    IReadOnlyList<NotePath> Waiting,
    IReadOnlyList<RelatedNote> Related,
    Exception? RelatedFailure = null,
    NewGroup? NewGroup = null,
    MissingWikiEntry? MissingWikiEntry = null)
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
/// Creates a note in the folder of its type and project, and commits it (ADR-005). The project may be inside a
/// group, which the note does not name (ADR-012). A spec goes inside the folder of its plan (ADR-007), and
/// a wiki page goes to the folder of its category, or to <c>wiki.md</c> (ADR-013). Links are stored by path
/// (ADR-008). The repository is read once.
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

        ProjectFolder? project = null;
        NewGroup? newGroup = null;
        if (metadata.Project is { } name)
        {
            var projects = ProjectFolders.From(paths);
            var folders = projects.FoldersOf(name);
            if (folders.Count > 1)
            {
                return ProjectInSeveralFolders(name, folders);
            }

            // Validated before, and only a note of type project has one.
            var group = GroupIn(command);
            project = folders.Count == 1 ? folders[0] : null;
            if (project is null)
            {
                if (metadata.Type != NoteType.Project)
                {
                    return ProjectNotFound(name, projects);
                }

                project = new ProjectFolder(name, group);
                if (ProblemsOfNew(project, projects) is { Count: > 0 } problems)
                {
                    return Failure.Invalid(problems);
                }

                newGroup = group is null || projects.Groups.Contains(group) ? null : new NewGroup(group, projects.Groups);
            }
            else if (group is not null && !paths.Any(project.HasOverviewAt))
            {
                return GroupForExistingProject(project);
            }
        }

        if (metadata.Type == NoteType.Spec)
        {
            var plans = NoteLayout.PlansIn(paths, project).ToHashSet(StringComparer.Ordinal);
            if (!plans.Contains(metadata.Plan!))
            {
                return PlanNotFound(metadata.Plan!, project, plans);
            }
        }

        // An overview that already exists gives its path here, so that the links, and the length of the body with
        // them, are those of the note that the answer names. The new note is a link candidate too, so that it can
        // link to itself.
        var newPath = NoteLayout.PathFor(metadata, project);
        var existingOverview = ExistingOverview(metadata.Type, newPath, paths);
        var path = existingOverview ?? newPath;
        var self = new LinkCandidate(path, metadata.Title, metadata.Project);
        var catalog = new LinkCatalog([.. scanned.Select(LinkCandidate.Of), self]);
        var body = LinkRewriter.Rewrite(note.Body, metadata.Project, catalog);

        // The limit holds for what is stored, so that the note can always be written again with its own text.
        if (TooLong("`body`", note.Body.Length, body.Body.Length) is { } tooLong)
        {
            return tooLong;
        }

        // Not left to the write, which would create the file again, with the old name, if it was deleted meanwhile
        // (ADR-014, rules 5 and 8).
        if (existingOverview is not null)
        {
            return TitleTaken(existingOverview);
        }

        var created = await notes.CreateAsync(
            newPath, NoteMarkdown.Write(note with { Body = body.Body }), metadata.Title, cancellationToken);

        if (!created.TryGetValue(out var stored, out var failure))
        {
            if (failure.Kind != FailureKind.Conflict)
            {
                return failure;
            }

            return path.Value == NoteLayout.WikiFile ? MainWikiPageTaken() : TitleTaken(path);
        }

        var waiting = SavedNote.WaitingFor(path, scanned, catalog);
        var missingEntry = metadata.Type == NoteType.Wiki ? MissingEntryOf(self, scanned, waiting) : null;
        var relatedNotes = await RelatedNotesFinder.FindAsync(related, stored.Path, metadata, body.Body, scanned, cancellationToken);

        return new SavedNote(
            stored.Path, stored.Revision, body.Links, waiting, relatedNotes.Notes, relatedNotes.Failure, newGroup, missingEntry);
    }

    // The overview that the folder of a new one already has, with either name, or null. The new name comes first when
    // the folder has both (ADR-014, rule 8). The type is checked because the path of another note can look like an
    // overview: the title "Overview" gives `notes/overview.md`.
    private static NotePath? ExistingOverview(NoteType type, NotePath newPath, IReadOnlyList<NotePath> paths)
    {
        if (type is not (NoteType.Project or NoteType.Wiki) || newPath.Value == NoteLayout.WikiFile)
        {
            return null;
        }

        var folder = newPath.Value[..(newPath.Value.LastIndexOf('/') + 1)];
        return paths.FirstOrDefault(path => path == newPath)
            ?? paths.FirstOrDefault(path => path.Value == $"{folder}{NoteLayout.OverviewFile}");
    }

    // Null when `wiki.md` links to the page, or waits for it, which the result already reports (ADR-013, rule 13).
    private static MissingWikiEntry? MissingEntryOf(
        LinkCandidate page, IReadOnlyList<ScannedNote> scanned, IReadOnlyList<NotePath> waiting)
    {
        if (page.Path.Value == NoteLayout.WikiFile)
        {
            return null;
        }

        if (scanned.FirstOrDefault(note => note.Path.Value == NoteLayout.WikiFile) is not { } main)
        {
            return new MissingWikiEntry(Link: null);
        }

        if (waiting.Contains(main.Path) || Backlinks.To(page.Path, [main]).Count > 0)
        {
            return null;
        }

        // Built as the stored form of a link by path, so that a title that cannot be shown in a link is left out.
        var target = page.Path.Value[..^NotePath.Extension.Length];
        return new MissingWikiEntry(LinkRewriter.Stored(new WikiLink(0, $"[[{target}]]", target, ShownText: null), page, heading: null));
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

        var group = GroupIn(command);
        var validType = NoteTypes.TryParse(command.Type?.Trim() ?? "", out var type);
        var isWiki = validType && type == NoteType.Wiki;
        // As for the kind, only the value is checked when the type is not valid.
        if (group is not null && validType && type != NoteType.Project)
        {
            problems.Add(
                "`group` is only for notes of type `project`, where it says which group the new project is created in. "
                + (isWiki
                    ? "Omit `group`: a wiki page names neither a project nor a group."
                    : "Omit `group`: any other note names at most its `project`, never the group."));
        }
        else if (group is not null && !Slug.IsValid(group))
        {
            var suggestion = Slug.From(group);
            problems.Add(
                "`group` must be the folder name of the group: lowercase letters, digits and hyphens"
                + (suggestion.Length > 0 ? $", such as `{suggestion}`." : "."));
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

            if (group is not null && group == project)
            {
                problems.Add(
                    $"`group` has the name of the project being created, `{slug}`, and a name is never both a group and a "
                    + "project. Use another `group`, or omit it to create the project without a group.");
            }
        }

        if (isWiki)
        {
            problems.AddRange(ProblemsOfWikiPage(title, command.Tags, project));

            // Refused whatever its value, so asking for a valid one would contradict the message.
            project = null;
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

    // Rules for saving only (ADR-013, rules 7 and 8): NoteMetadata does not have them, so that pages in the old
    // layout or written by hand can still be read and updated.
    private static IEnumerable<string> ProblemsOfWikiPage(string title, IReadOnlyList<string>? tags, string? project)
    {
        var categories = WikiCategories.In([.. (tags ?? []).Select(NoteMetadata.NormalizeTag)]);
        var allowed = string.Join(", ", WikiCategories.All.Select(category => $"`{category.Tag}`"));

        if (categories.Count > 1)
        {
            var found = string.Join(", ", categories.Select(category => $"`{category.Tag}`"));
            yield return $"`tags` has more than one wiki category: {found}. Keep only one of {allowed}, which decides the "
                + "folder of the page. Only the main page of the wiki has none: its title is \"Wiki\".";
        }
        else if (categories.Count == 0 && Slug.From(title) != NoteLayout.WikiSlug)
        {
            yield return $"`tags` must have the category of the wiki page, which decides its folder: exactly one of {allowed}. "
                + $"To save the main page of the wiki, `{NoteLayout.WikiFile}`, use the title \"Wiki\" and none of these tags.";
        }

        if (!string.IsNullOrWhiteSpace(project))
        {
            yield return "`project` is not for notes of type `wiki`: a project has no wiki page, and "
                + $"`{NoteLayout.WikiFile}` links to its overview. To write about the project, update its overview. If the page "
                + "is about another subject, omit `project`.";
        }
    }

    private static string? GroupIn(SaveNoteCommand command) =>
        string.IsNullOrWhiteSpace(command.Group) ? null : command.Group.Trim();

    // The names refused because of what the base holds (ADR-012, rules 6, 7 and 12). An existing group may have a
    // reserved name, given by hand, and still receive projects.
    private static List<string> ProblemsOfNew(ProjectFolder project, ProjectFolders projects)
    {
        var problems = new List<string>();

        if (ProjectFolders.IsReserved(project.Name))
        {
            problems.Add(
                $"The title creates the project `{project.Name}`, a name reserved for a folder of Engrama. "
                + "Use a more specific title.");
        }
        else if (projects.Groups.Contains(project.Name))
        {
            problems.Add(
                $"The title creates the project `{project.Name}`, but `{project.Name}` is an existing group, and a name is "
                + "never both a group and a project. Use another title. To create a project inside that group, use the "
                + $"title of the project and set `group` to `{project.Name}`.");
        }

        if (project.Group is not { } group)
        {
            return problems;
        }

        if (projects.FoldersOf(group) is [var existing, ..])
        {
            problems.Add(
                $"`group` is `{group}`, but `{group}` is an existing project, in `{existing.Path}`, and a name is never both a "
                + "group and a project. Use another `group`, or omit it to create the project without a group.");
        }
        else if (ProjectFolders.IsReserved(group) && !projects.Groups.Contains(group))
        {
            problems.Add(
                $"`group` is `{group}`, a name reserved for a folder of Engrama. Use another `group`, or omit it to create "
                + "the project without a group.");
        }

        return problems;
    }

    // Its overview goes to the folder it already has (ADR-012, rule 13).
    private static Failure GroupForExistingProject(ProjectFolder project) =>
        Failure.Invalid(
        [
            $"The project `{project.Name}` already exists in `{project.Path}`, without an overview, and `group` is only for a "
            + "new project. Omit `group` to save the overview in that folder.",
        ]);

    private static Failure ProjectNotFound(string project, ProjectFolders projects)
    {
        var names = projects.Projects.Select(folder => folder.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var existing = projects.Projects.Count == 0
            ? "There are no projects yet."
            : "The existing projects are: " + string.Join(", ", names.Select(name => $"`{name}`")) + ".";

        return new Failure(
            FailureKind.NotFound,
            $"The project `{project}` does not exist. {existing} Use one of them, omit `project` for general "
            + "knowledge, or create the project first by saving a note of type `project` whose title is the name "
            + "of the project.");
    }

    // Only files moved or written by hand get here, so only the user can tell which folder is right.
    private static Failure ProjectInSeveralFolders(string project, IReadOnlyList<ProjectFolder> folders) =>
        new(
            FailureKind.Conflict,
            $"The project `{project}` is in more than one folder: "
            + string.Join(", ", folders.Select(folder => $"`{folder.Path}`"))
            + ". Nothing was saved, because a project has only one folder. Tell the user, who has to move the notes "
            + "into one of these folders, or rename one of the projects, before you save again.");

    private static Failure PlanNotFound(string plan, ProjectFolder? project, HashSet<string> plans)
    {
        var scope = project is null ? "without a project" : $"of the project `{project.Name}`";
        var where = project is null ? "without a project" : $"in the project `{project.Name}`";
        var create = project is null
            ? "create the plan first by saving a note of type `plan` without `project`"
            : $"create the plan first by saving a note of type `plan` with the project `{project.Name}`";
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

    // There is only one main page, so the message does not suggest saving under another name (ADR-013, rule 7).
    private static Failure MainWikiPageTaken() =>
        new(
            FailureKind.Conflict,
            $"The main page of the wiki already exists, at `{NoteLayout.WikiFile}`. Nothing was saved, because there is only "
            + "one. Read it with `read_note`, merge the new content into it and save the complete text with "
            + "`update_note` and the revision you read.");

    private static Failure TitleTaken(NotePath path) =>
        new(
            FailureKind.Conflict,
            $"A note already exists at `{path}`. Nothing was saved. If it is about the same subject, read it with "
            + "`read_note`, merge the new content into it and save the complete text with `update_note` and the "
            + "revision you read. If the subject is different, use a more specific title. For recurring notes, "
            + "such as weekly meetings, put the date in the title.");
}
