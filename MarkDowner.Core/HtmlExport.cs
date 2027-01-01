using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace MarkDowner.Core;

public static class HtmlExport
{
    public static async Task WriteAsync(string destination, string markdown, string root, string notePath,
        ReaderScheme scheme, bool dark, bool leftAligned)
    {
        var rendered = MarkdownDocument.Render(markdown);
        using var html = new HtmlParser().ParseDocument(rendered.Html);
        await PrepareResourcesAsync(html, root, notePath, forWord: false);

        var contents = "";
        if (rendered.Headings.Count > 0)
        {
            var items = rendered.Headings.Select(h =>
                $"<li style=\"margin-inline-start:{h.Level - 1}em\"><a href=\"#{Uri.EscapeDataString(h.Id)}\">{WebUtility.HtmlEncode(h.Text)}</a></li>");
            contents = "<nav aria-label=\"Table of contents\"><details open><summary>Table of contents</summary><ul>" +
                string.Concat(items) + "</ul></details></nav>";
        }
        var page = ReaderPage.Build(contents + html.Body!.InnerHtml, Path.GetFileNameWithoutExtension(notePath),
            dark, false, leftAligned, scheme);
        await File.WriteAllTextAsync(destination, page);
    }

    internal static async Task PrepareResourcesAsync(IDocument html, string root, string notePath, bool forWord)
    {
        foreach (var image in html.QuerySelectorAll("img"))
        {
            var url = image.GetAttribute("src") ?? "";
            var end = url.IndexOfAny(['?', '#']);
            var source = Uri.UnescapeDataString(end < 0 ? url : url[..end]);
            var type = Path.GetExtension(source).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".gif" => "image/gif",
                ".webp" when !forWord => "image/webp", ".svg" when !forWord => "image/svg+xml", _ => null
            };
            if (type is null || Path.IsPathRooted(source) || source.Contains(':') || Uri.TryCreate(source, UriKind.Absolute, out _))
            {
                image.Replace(html.CreateTextNode(image.GetAttribute("alt") ?? ""));
                continue;
            }
            var path = DocumentStore.ResolveInsideRoot(root, Path.Combine(Path.GetDirectoryName(notePath)!, source));
            if (new FileInfo(path).Length > 20_000_000)
                throw new IOException($"Image exceeds the 20 MB limit: {source}");
            var bytes = await File.ReadAllBytesAsync(path);
            image.SetAttribute("src", $"data:{type};base64,{Convert.ToBase64String(bytes)}");
        }
        foreach (var link in html.QuerySelectorAll("a[href]"))
        {
            var href = link.GetAttribute("href")!;
            if (href.StartsWith('#'))
                continue;
            if (Uri.TryCreate(href, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
                link.SetAttribute("href", uri.AbsoluteUri);
            else
                link.RemoveAttribute("href");
        }
    }
}
