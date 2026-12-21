namespace Engrama.Core.Notes.Links;

/// <summary>
/// A link as written in the body of a note: <c>[[target]]</c> or <c>[[target|shown text]]</c> (ADR-008).
/// </summary>
/// <param name="Start">The position of the opening <c>[[</c> in the body.</param>
/// <param name="Text">The whole link, brackets included.</param>
/// <param name="Target">What comes before the first <c>|</c>, trimmed and never empty.</param>
/// <param name="ShownText">What comes after the first <c>|</c>, or null when there is none or it is blank.</param>
public sealed record WikiLink(int Start, string Text, string Target, string? ShownText)
{
    public int Length => Text.Length;

    /// <summary>
    /// The links of a body, in order. A link is on one line. Text inside fenced code blocks and inline code
    /// spans is not linked (rule 4). Indented code blocks are not detected.
    /// </summary>
    public static IReadOnlyList<WikiLink> Extract(string body)
    {
        var links = new List<WikiLink>();
        var fence = (Character: '\0', Length: 0);
        var lineStart = 0;

        while (lineStart <= body.Length)
        {
            var newline = body.IndexOf('\n', lineStart);
            var lineEnd = newline < 0 ? body.Length : newline;
            var line = body[lineStart..lineEnd].TrimEnd('\r');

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
                ScanLine(line, lineStart, links);
            }

            if (newline < 0)
            {
                break;
            }

            lineStart = newline + 1;
        }

        return links;
    }

    // A line that opens or closes a fenced code block: three or more backticks or tildes, indented by at most
    // three spaces. Only a marker with nothing after it closes a block.
    private static (char Character, int Length, bool ClosesFence)? FenceOf(string line)
    {
        var indent = line.Length - line.TrimStart(' ').Length;
        if (indent > 3 || indent == line.Length || line[indent] is not ('`' or '~'))
        {
            return null;
        }

        var character = line[indent];
        var end = indent;
        while (end < line.Length && line[end] == character)
        {
            end++;
        }

        var length = end - indent;
        return length < 3 ? null : (character, length, line[end..].Trim().Length == 0);
    }

    private static void ScanLine(string line, int offset, List<WikiLink> links)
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
            var content = line[(start + 2)..close];
            var pipe = content.IndexOf('|', StringComparison.Ordinal);
            var target = (pipe < 0 ? content : content[..pipe]).Trim();
            var shown = pipe < 0 ? null : content[(pipe + 1)..];

            if (target.Length > 0)
            {
                links.Add(new WikiLink(
                    offset + start,
                    line[start..(close + 2)],
                    target,
                    string.IsNullOrWhiteSpace(shown) ? null : shown));
            }

            position = close + 2;
        }
    }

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
}
