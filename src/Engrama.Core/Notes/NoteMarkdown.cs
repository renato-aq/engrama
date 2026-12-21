using System.Globalization;
using System.Text;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Engrama.Core.Notes;

/// <summary>
/// Converts a note to and from its file: Markdown with YAML front matter.
/// </summary>
public static class NoteMarkdown
{
    // Far more than real front matter needs. Parsing time grows quadratically with nested YAML.
    public const int MaxFrontMatterLength = 16_000;

    private const string Delimiter = "---";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Fields that Engrama does not know are accepted and ignored, because the user may have their own.
    /// </summary>
    public static Result<Note> Parse(string markdown)
    {
        if (!TrySplit(markdown, out var yaml, out var body, out _))
        {
            return Failure.Invalid(
                [$"The note must start with front matter: YAML fields between two lines containing only `{Delimiter}`."]);
        }

        if (yaml.Length > MaxFrontMatterLength)
        {
            return Failure.Invalid(
                [$"The front matter has {yaml.Length} characters. The maximum is {MaxFrontMatterLength}."]);
        }

        var problems = new List<string>();
        Fields fields;

        try
        {
            fields = ReadFields(yaml, problems);
        }
        catch (YamlException exception)
        {
            // The opening delimiter is the first line of the file.
            return Failure.Invalid(
                [$"The front matter is not valid YAML, near line {exception.Start.Line + 1} of the note. "
                    + "Put quotes around values with special characters, such as `: ` or ` #`."]);
        }

        var created = ValidateCreated(fields.Created, problems);
        var metadata = NoteMetadata.Validate(
            fields.Title, fields.Type, fields.Tags, fields.Project, fields.Plan, fields.Kind, created, problems);

        return problems.Count > 0 ? Failure.Invalid(problems) : new Note(metadata, body);
    }

    /// <summary>
    /// Where the body starts in the text of a note: right after the line that closes the front matter, so
    /// that everything before it can be kept byte for byte. -1 when the text has no front matter. It splits the
    /// text exactly as <see cref="Parse"/> does.
    /// </summary>
    public static int BodyOffset(string markdown) => TrySplit(markdown, out _, out _, out var offset) ? offset : -1;

    public static string Write(Note note)
    {
        var metadata = note.Metadata;
        var yaml = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        var emitter = new Emitter(yaml, EmitterSettings.Default.WithBestWidth(int.MaxValue).WithNewLine("\n"));

        emitter.Emit(new StreamStart());
        emitter.Emit(new DocumentStart());
        emitter.Emit(new MappingStart());

        EmitField("title", metadata.Title);
        EmitField("type", NoteTypes.NameOf(metadata.Type));

        if (metadata.Tags.Count > 0)
        {
            emitter.Emit(new Scalar("tags"));
            emitter.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, true, SequenceStyle.Flow));
            foreach (var tag in metadata.Tags)
            {
                emitter.Emit(Text(tag));
            }

            emitter.Emit(new SequenceEnd());
        }

        if (metadata.Project is not null)
        {
            EmitField("project", metadata.Project);
        }

        if (metadata.Plan is not null)
        {
            EmitField("plan", metadata.Plan);
        }

        if (metadata.Kind is { } kind)
        {
            EmitField("kind", ProjectKinds.NameOf(kind));
        }

        emitter.Emit(new Scalar("created"));
        emitter.Emit(new Scalar(metadata.Created.ToString(DateFormat, CultureInfo.InvariantCulture)));

        emitter.Emit(new MappingEnd());
        emitter.Emit(new DocumentEnd(isImplicit: true));
        emitter.Emit(new StreamEnd());

        return $"{Delimiter}\n{yaml.ToString().TrimEnd('\n')}\n{Delimiter}\n\n{note.Body.Trim('\r', '\n')}\n";

        void EmitField(string name, string value)
        {
            emitter.Emit(new Scalar(name));
            emitter.Emit(Text(value));
        }
    }

    // The one splitter of front matter and body. Lines end as for StringReader.ReadLine: with "\r\n", "\n" or
    // a bare "\r". The offset is in the original text, byte order marks included.
    private static bool TrySplit(string markdown, out string yaml, out string body, out int bodyOffset)
    {
        yaml = "";
        body = "";
        bodyOffset = -1;

        var position = 0;
        while (position < markdown.Length && markdown[position] == '\uFEFF')
        {
            position++;
        }

        var lines = new StringBuilder();
        for (var first = true; position < markdown.Length; first = false)
        {
            var end = markdown.IndexOfAny(['\r', '\n'], position);
            var line = markdown[position..(end < 0 ? markdown.Length : end)];
            var next = end < 0 ? markdown.Length
                : markdown[end] == '\r' && end + 1 < markdown.Length && markdown[end + 1] == '\n' ? end + 2
                : end + 1;

            if (first)
            {
                if (line.TrimEnd() != Delimiter)
                {
                    return false;
                }
            }
            else if (line.TrimEnd() == Delimiter)
            {
                yaml = lines.ToString();
                bodyOffset = next;
                body = markdown[next..].TrimStart('\r', '\n');
                return true;
            }
            else
            {
                lines.Append(line).Append('\n');
            }

            position = next;
        }

        return false;
    }

    // Reads events instead of deserializing: values stay as the text the user typed, aliases are never
    // expanded, and nested values of unknown fields are skipped without recursion.
    private static Fields ReadFields(string yaml, List<string> problems)
    {
        var fields = new Fields();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var parser = new Parser(new StringReader(yaml));

        parser.Consume<StreamStart>();
        if (parser.TryConsume<StreamEnd>(out _))
        {
            return fields;
        }

        parser.Consume<DocumentStart>();
        if (!parser.TryConsume<MappingStart>(out _))
        {
            problems.Add("The front matter must be a list of `field: value` lines.");
            return fields;
        }

        while (!parser.TryConsume<MappingEnd>(out _))
        {
            if (!parser.TryConsume<Scalar>(out var key))
            {
                parser.SkipThisAndNestedEvents();
                parser.SkipThisAndNestedEvents();
                continue;
            }

            if (!seen.Add(key.Value))
            {
                problems.Add($"`{key.Value}` appears more than once.");
            }

            switch (key.Value)
            {
                case "title":
                    fields.Title = ReadText(parser, key.Value, problems);
                    break;
                case "type":
                    fields.Type = ReadText(parser, key.Value, problems);
                    break;
                case "tags":
                    fields.Tags = ReadTags(parser, problems);
                    break;
                case "project":
                    fields.Project = ReadText(parser, key.Value, problems);
                    break;
                case "plan":
                    fields.Plan = ReadText(parser, key.Value, problems);
                    break;
                case "kind":
                    fields.Kind = ReadText(parser, key.Value, problems);
                    break;
                case "created":
                    fields.Created = ReadText(parser, key.Value, problems);
                    break;
                default:
                    parser.SkipThisAndNestedEvents();
                    break;
            }
        }

        parser.Consume<DocumentEnd>();
        parser.Consume<StreamEnd>();

        return fields;
    }

    private static string? ReadText(Parser parser, string field, List<string> problems)
    {
        if (parser.TryConsume<Scalar>(out var scalar))
        {
            return IsNull(scalar) ? null : scalar.Value;
        }

        parser.SkipThisAndNestedEvents();
        problems.Add($"`{field}` must be text.");
        return null;
    }

    private static List<string> ReadTags(Parser parser, List<string> problems)
    {
        const string Problem = "`tags` must be a list of texts, such as `[kubernetes, security]`.";
        var tags = new List<string>();

        if (parser.TryConsume<Scalar>(out var single))
        {
            if (!IsNull(single))
            {
                problems.Add(Problem);
            }

            return tags;
        }

        if (!parser.TryConsume<SequenceStart>(out _))
        {
            parser.SkipThisAndNestedEvents();
            problems.Add(Problem);
            return tags;
        }

        var valid = true;
        while (!parser.TryConsume<SequenceEnd>(out _))
        {
            if (parser.TryConsume<Scalar>(out var tag))
            {
                tags.Add(tag.Value);
            }
            else
            {
                parser.SkipThisAndNestedEvents();
                valid = false;
            }
        }

        if (!valid)
        {
            problems.Add(Problem);
        }

        return tags;
    }

    private static DateOnly ValidateCreated(string? created, List<string> problems)
    {
        if (!DateOnly.TryParseExact(
            created, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            problems.Add("`created` is required and must be a date in the format `YYYY-MM-DD`.");
        }

        return date;
    }

    private static bool IsNull(Scalar scalar) =>
        scalar.Style == ScalarStyle.Plain && scalar.Value is "" or "~" or "null" or "Null" or "NULL";

    // Without quotes, other YAML readers would take values such as `true` or `2026` for other types.
    private static Scalar Text(string value)
    {
        var ambiguous = char.IsAsciiDigit(value[0])
            || value[0] is '.' or '+' or '-' or '~'
            || value.ToUpperInvariant() is "NULL" or "TRUE" or "FALSE" or "YES" or "NO" or "ON" or "OFF" or "Y" or "N";

        return new Scalar(
            AnchorName.Empty,
            TagName.Empty,
            value,
            ambiguous ? ScalarStyle.DoubleQuoted : ScalarStyle.Any,
            isPlainImplicit: true,
            isQuotedImplicit: true);
    }

    private sealed class Fields
    {
        public string? Title { get; set; }

        public string? Type { get; set; }

        public List<string>? Tags { get; set; }

        public string? Project { get; set; }

        public string? Plan { get; set; }

        public string? Kind { get; set; }

        public string? Created { get; set; }
    }
}
