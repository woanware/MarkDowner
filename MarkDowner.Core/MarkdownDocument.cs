using System.Text;
using Markdig;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkDowner.Core;

public sealed record Heading(string Text, string Id, int Level, int Line);
public sealed record RenderedDocument(string Html, IReadOnlyList<Heading> Headings);

public static class MarkdownDocument
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseTaskLists()
        .UseAutoLinks()
        .UseEmphasisExtras()
        .UseAutoIdentifiers()
        .DisableHtml()
        .Build();

    public static RenderedDocument Render(string source)
    {
        var document = Markdown.Parse(source, Pipeline);
        var headings = document.Descendants<HeadingBlock>()
            .Select(h => new Heading(InlineText(h.Inline), h.GetAttributes().Id ?? "", h.Level, h.Line))
            .ToArray();
        return new(Markdown.ToHtml(document, Pipeline), headings);
    }

    private static string InlineText(ContainerInline? container)
    {
        var text = new StringBuilder();
        if (container is null)
            return "";
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal: text.Append(literal.Content); break;
                case CodeInline code: text.Append(code.Content); break;
                case LineBreakInline: text.Append(' '); break;
                case ContainerInline child: text.Append(InlineText(child)); break;
            }
        }
        return text.ToString();
    }
}
