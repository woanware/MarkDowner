using System.Text.RegularExpressions;

namespace MarkDowner.Core;

public sealed record TextEdit(string Text, int SelectionStart, int SelectionLength);

public static class MarkdownFormatting
{
    public static string GetLineEnding(string text)
    {
        var match = Regex.Match(text, @"\r\n|\r|\n");
        return match.Success ? match.Value : Environment.NewLine;
    }

    public static TextEdit CodeBlock(string text, int start, int length)
    {
        var newline = GetLineEnding(text);
        var before = (start > 0 && text[start - 1] is not '\n' and not '\r' ? newline : "") + "```" + newline;
        var end = start + length;
        var after = newline + "```" + (end < text.Length && text[end] is not '\n' and not '\r' ? newline : "");
        return Wrap(text, start, length, before, after, "code");
    }

    public static TextEdit Wrap(string text, int start, int length, string before, string after, string placeholder)
    {
        var selected = length == 0 ? placeholder : text.Substring(start, length);
        return new(text.Remove(start, length).Insert(start, before + selected + after),
            start + before.Length, selected.Length);
    }

    public static TextEdit PrefixLines(string text, int start, int length, string prefix)
    {
        var breaks = Regex.Matches(text, @"\r\n|\r|\n");
        var first = breaks.LastOrDefault(m => m.Index + m.Length <= start) is { } previous
            ? previous.Index + previous.Length : 0;
        var selectionEnd = start + length;
        var lastPosition = length > 0 && text[selectionEnd - 1] is '\n' or '\r' ? selectionEnd - 1 : selectionEnd;
        var last = breaks.FirstOrDefault(m => m.Index + m.Length > lastPosition)?.Index ?? text.Length;
        var block = text[first..last];
        var formatted = prefix + Regex.Replace(block, @"\r\n|\r|\n", m => m.Value + prefix);
        return new(text[..first] + formatted + text[last..], first, formatted.Length);
    }
}
