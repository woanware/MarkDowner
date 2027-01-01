using AngleSharp.Html.Parser;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using HtmlToOpenXml;

namespace MarkDowner.Core;

public static class WordExport
{
    public static async Task WriteAsync(string destination, string markdown, string root, string notePath)
    {
        using var html = new HtmlParser().ParseDocument(MarkdownDocument.Render(markdown).Html);
        await HtmlExport.PrepareResourcesAsync(html, root, notePath, forWord: true);
        foreach (var checkbox in html.QuerySelectorAll("input[type=checkbox]"))
            checkbox.Replace(html.CreateTextNode(checkbox.HasAttribute("checked") ? "[x]" : "[ ]"));

        using var package = WordprocessingDocument.Create(destination, WordprocessingDocumentType.Document);
        var main = package.AddMainDocumentPart();
        main.Document = new Document(new Body());
        var converter = new HtmlConverter(main) { ImageProcessing = ImageProcessingMode.EmbedDataUriOnly };
        await converter.ParseBody(html.Body!.InnerHtml);
    }
}
