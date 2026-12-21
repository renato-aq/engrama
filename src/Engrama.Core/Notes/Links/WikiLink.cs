using System.Text.RegularExpressions;

namespace Engrama.Core.Notes.Links;

/// <summary>
/// A link as written in the body of a note: <c>[[target]]</c> or <c>[[target|shown text]]</c> (ADR-008).
/// </summary>
/// <param name="Start">The position of the link in the body: its <c>!</c> for an embed, otherwise its <c>[[</c>.</param>
/// <param name="Text">The whole link, brackets and the <c>!</c> of an embed included.</param>
/// <param name="Target">What comes before the first <c>|</c> or <c>\|</c>, trimmed and never empty.</param>
/// <param name="ShownText">What comes after it, or null when there is none or it is blank.</param>
/// <param name="EscapedPipe">Whether the separator was written <c>\|</c>, as a table cell needs.</param>
/// <param name="InTable">Whether the link is in a row of a Markdown table, where a <c>|</c> splits the cell.</param>
/// <param name="IsEmbed">Whether a <c>!</c> comes before it, which embeds the target in Obsidian.</param>
public sealed partial record WikiLink(
    int Start, string Text, string Target, string? ShownText, bool EscapedPipe = false, bool InTable = false, bool IsEmbed = false)
{
    public int Length => Text.Length;

    /// <summary>
    /// A link to a heading or block of the note that holds it, such as <c>[[#Rollback]]</c>: it points to no
    /// other note, so it is never resolved, rewritten or reported.
    /// </summary>
    public bool IsInNote => Target.StartsWith('#');

    /// <summary>
    /// The separator to write between target and shown text: <c>\|</c> when the link had it or sits in a table.
    /// </summary>
    public string Separator => EscapedPipe || InTable ? "\\|" : "|";

    /// <summary>
    /// The target before its first <c>#</c>, with <c>.md</c> added when missing, as a path; null when that is not
    /// a valid path (rule 5). Whether a note is there is up to the caller.
    /// </summary>
    public NotePath? TargetPath
    {
        get
        {
            var hash = Target.IndexOf('#', StringComparison.Ordinal);
            var name = hash < 0 ? Target : Target[..hash].TrimEnd();
            var text = name.EndsWith(NotePath.Extension, StringComparison.Ordinal) ? name : name + NotePath.Extension;

            return NotePath.Parse(text).TryGetValue(out var path, out _) ? path : null;
        }
    }

    /// <summary>
    /// The links of a body, in order (rules 1 to 4). A link is on one line. Not links: text inside fenced code
    /// blocks and inline code spans, a link escaped with <c>\</c>, a link followed by <c>(</c>, which is the
    /// text of a Markdown link, and an embed of a file that is not a note, such as <c>![[diagram.png]]</c>.
    /// Indented code blocks without a fence, HTML comments and code spans that cross lines are not detected.
    /// </summary>
    public static IReadOnlyList<WikiLink> Extract(string body)
    {
        var links = new List<WikiLink>();
        var lines = Lines(body);
        var tables = TableRows(lines);
        (char Character, int Length) fence = ('\0', 0);

        for (var index = 0; index < lines.Count; index++)
        {
            var (offset, line) = lines[index];

            if (FenceOf(line) is { } marker)
            {
                if (fence.Length == 0)
                {
                    fence = (marker.Character, marker.Length);
                }
                else if (marker.Character == fence.Character && marker.Length >= fence.Length && marker.ClosesFence)
                {
                    fence = ('\0', 0);
                }
            }
            else if (fence.Length == 0)
            {
                ScanLine(line, offset, tables[index], links);
            }
        }

        return links;
    }

    private static List<(int Offset, string Line)> Lines(string body)
    {
        var lines = new List<(int, string)>();
        for (var start = 0; ;)
        {
            var newline = body.IndexOf('\n', start);
            var end = newline < 0 ? body.Length : newline;
            lines.Add((start, body[start..end].TrimEnd('\r')));

            if (newline < 0)
            {
                return lines;
            }

            start = newline + 1;
        }
    }

    // A row is in a table when it starts with `|`, or when it belongs to a block of lines that holds a delimiter
    // row such as `|---|:---:|` or `--- | ---`. A blank line ends the block.
    private static bool[] TableRows(List<(int Offset, string Line)> lines)
    {
        var rows = new bool[lines.Count];
        var blockStart = 0;

        for (var index = 0; index <= lines.Count; index++)
        {
            if (index < lines.Count && Unquoted(lines[index].Line).Trim().Length > 0)
            {
                rows[index] = Unquoted(lines[index].Line).StartsWith('|');
                continue;
            }

            var block = Enumerable.Range(blockStart, index - blockStart);
            if (block.Any(row => DelimiterRow().IsMatch(Unquoted(lines[row].Line))))
            {
                foreach (var row in block)
                {
                    rows[row] = true;
                }
            }

            blockStart = index + 1;
        }

        return rows;
    }

    // The line without its indentation and block quote markers, so that a table or a fence inside a quote or
    // an Obsidian callout counts. A quoted blank line, such as `>`, is blank.
    private static string Unquoted(string line) => line.TrimStart(' ', '\t', '>');

    // A line that opens or closes a fenced code block: three or more backticks or tildes, after any spaces,
    // tabs and block quote markers, so that fences inside list items and quotes count. A backtick fence whose
    // rest of line holds a backtick is inline code instead. Only a marker with nothing after it closes a block.
    private static (char Character, int Length, bool ClosesFence)? FenceOf(string line)
    {
        var start = line.Length - Unquoted(line).Length;

        if (start == line.Length || line[start] is not ('`' or '~'))
        {
            return null;
        }

        var character = line[start];
        var end = start;
        while (end < line.Length && line[end] == character)
        {
            end++;
        }

        var rest = line[end..];
        if (end - start < 3 || (character == '`' && rest.Contains('`', StringComparison.Ordinal)))
        {
            return null;
        }

        return (character, end - start, rest.Trim().Length == 0);
    }

    private static void ScanLine(string line, int offset, bool inTable, List<WikiLink> links)
    {
        var position = 0;
        while (position < line.Length)
        {
            if (line[position] == '`')
            {
                position = SkipCodeSpan(line, position);
                continue;
            }

            if (!line.AsSpan(position).StartsWith("[["))
            {
                position++;
                continue;
            }

            var close = line.IndexOf("]]", position + 2, StringComparison.Ordinal);
            if (close < 0)
            {
                return;
            }

            // In `[[a [[b]]` the link is the innermost one, as in Obsidian.
            var start = line.LastIndexOf("[[", close - 1, close - position, StringComparison.Ordinal);
            position = close + 2;

            var escaped = start > 0 && line[start - 1] == '\\';
            var followedByParenthesis = position < line.Length && line[position] == '(';
            if (escaped || followedByParenthesis)
            {
                continue;
            }

            if (Parse(line[(start + 2)..close]) is not { } parts)
            {
                continue;
            }

            var isEmbed = start > 0 && line[start - 1] == '!';
            if (isEmbed && IsAttachment(parts.Target))
            {
                continue;
            }

            var first = isEmbed ? start - 1 : start;
            links.Add(new WikiLink(
                offset + first, line[first..position], parts.Target, parts.ShownText, parts.EscapedPipe, inTable, isEmbed));
        }
    }

    private static (string Target, string? ShownText, bool EscapedPipe)? Parse(string content)
    {
        var pipe = content.IndexOf('|', StringComparison.Ordinal);
        var escaped = pipe > 0 && content[pipe - 1] == '\\';
        var target = (pipe < 0 ? content : content[..(escaped ? pipe - 1 : pipe)]).Trim();
        var shown = pipe < 0 ? null : content[(pipe + 1)..];

        return target.Length == 0 ? null : (target, string.IsNullOrWhiteSpace(shown) ? null : shown, escaped);
    }

    // A file name with an extension other than `.md`, such as `diagram.png` or `specs/report.pdf#page=2`.
    private static bool IsAttachment(string target) =>
        FileExtension().Match(target.Split('#')[0].Trim()) is { Success: true } match
        && !match.Groups[1].Value.Equals("md", StringComparison.OrdinalIgnoreCase);

    // A run of backticks opens a code span that a run of the same length closes, on the same line. Without
    // one, the backticks are plain text.
    private static int SkipCodeSpan(string line, int position)
    {
        var length = 1;
        while (position + length < line.Length && line[position + length] == '`')
        {
            length++;
        }

        var search = position + length;
        while (search < line.Length)
        {
            var next = line.IndexOf('`', search);
            if (next < 0)
            {
                break;
            }

            var run = 1;
            while (next + run < line.Length && line[next + run] == '`')
            {
                run++;
            }

            if (run == length)
            {
                return next + run;
            }

            search = next + run;
        }

        return position + length;
    }

    [GeneratedRegex(@"^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)+\|?\s*$|^\s*\|\s*:?-{3,}:?\s*\|\s*$")]
    private static partial Regex DelimiterRow();

    [GeneratedRegex(@"\.([A-Za-z0-9]{1,5})$")]
    private static partial Regex FileExtension();
}
