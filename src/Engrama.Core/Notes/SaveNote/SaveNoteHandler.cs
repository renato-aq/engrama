namespace Engrama.Core.Notes.SaveNote;

public sealed record SaveNoteCommand(
    string? Title, string? Type, string? Body, IReadOnlyList<string>? Tags, string? Project, string? Plan = null);

public sealed record SavedNote(NotePath Path, string Revision);

/// <summary>
/// Creates a note in the folder of its type and project, and commits it (ADR-005). A spec goes inside the
/// folder of its plan (ADR-007).
/// </summary>
public sealed class SaveNoteHandler(INoteRepository notes, TimeProvider time)
{
    public const int MaxBodyLength = 100_000;

    public async Task<Result<SavedNote>> HandleAsync(SaveNoteCommand command, CancellationToken cancellationToken)
    {
        if (!Validate(command).TryGetValue(out var note, out var invalid))
        {
            return invalid;
        }

        var metadata = note.Metadata;
        var checksProject = metadata.Type != NoteType.Project && metadata.Project is not null;
        var checksPlan = metadata.Type == NoteType.Spec;
        IReadOnlyList<NotePath> paths = checksProject || checksPlan ? await notes.ListAsync(cancellationToken) : [];

        if (checksProject)
        {
            var projects = paths.Select(NoteLayout.ProjectOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
            if (!projects.Contains(metadata.Project!))
            {
                return ProjectNotFound(metadata.Project!, projects);
            }
        }

        if (checksPlan)
        {
            var plans = NoteLayout.PlansIn(paths, metadata.Project).ToHashSet(StringComparer.Ordinal);
            if (!plans.Contains(metadata.Plan!))
            {
                return PlanNotFound(metadata.Plan!, metadata.Project, plans);
            }
        }

        var path = NoteLayout.PathFor(metadata);
        var created = await notes.CreateAsync(path, NoteMarkdown.Write(note), metadata.Title, cancellationToken);

        if (!created.TryGetValue(out var stored, out var failure))
        {
            return failure.Kind == FailureKind.Conflict ? TitleTaken(path) : failure;
        }

        return new SavedNote(stored.Path, stored.Revision);
    }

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
        var metadata = NoteMetadata.Create(title, command.Type, command.Tags, project, command.Plan, today);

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
