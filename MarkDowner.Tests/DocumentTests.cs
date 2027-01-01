using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using MarkDowner.Core;

namespace MarkDowner.Tests;

public sealed class DocumentTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "MarkDowner-tests-" + Guid.NewGuid().ToString("N"));

    public DocumentTests() => Directory.CreateDirectory(root);

    [Fact]
    public void ReaderScheme_IsRestoredByANewInstanceWithoutOpeningANote()
    {
        var directory = Path.Combine(root, "preferences");
        var firstRun = new ReaderPreferences(directory);
        Assert.Equal(ReaderScheme.Classic, firstRun.Load());
        Assert.False(Directory.Exists(directory));
        firstRun.Save(ReaderScheme.Forest);
        Assert.Equal(ReaderScheme.Forest, new ReaderPreferences(directory).Load());
        firstRun.Save(ReaderScheme.Classic);
        Assert.Equal(ReaderScheme.Classic, new ReaderPreferences(directory).Load());
    }

    [Fact]
    public void ReaderScheme_UnknownPreferenceCanBeReplaced()
    {
        File.WriteAllText(Path.Combine(root, "reader-scheme.txt"), "ObsoletePalette");
        var preferences = new ReaderPreferences(root);
        Assert.Throws<InvalidDataException>(() => preferences.Load());
        preferences.Save(ReaderScheme.Iris);
        Assert.Equal(ReaderScheme.Iris, preferences.Load());
    }

    [Fact]
    public void Scan_PreservesNestedFoldersAndOnlyIncludesMarkdown()
    {
        Directory.CreateDirectory(Path.Combine(root, "Guides", "Deep"));
        File.WriteAllText(Path.Combine(root, "Welcome.MD"), "# Welcome");
        File.WriteAllText(Path.Combine(root, "ignored.txt"), "not Markdown");
        File.WriteAllText(Path.Combine(root, "Guides", "Deep", "Notes.markdown"), "# Notes");

        var result = DocumentStore.Scan(root);

        Assert.Empty(result.Warnings);
        Assert.Equal(["Guides", "Welcome.MD"], result.Nodes.Select(n => n.Name));
        Assert.Equal("Notes.markdown", Assert.Single(Assert.Single(result.Nodes[0].Children).Children).Name);
    }

    [Fact]
    public void ResolveInsideRoot_RejectsEscapeAndSiblingWithSamePrefix()
    {
        Assert.Throws<IOException>(() => DocumentStore.ResolveInsideRoot(root, @"..\secret.md"));
        Assert.Throws<IOException>(() => DocumentStore.ResolveInsideRoot(root, root + "-other\\secret.md"));
        var path = Path.Combine(root, "note.md");
        File.WriteAllText(path, "");
        Assert.Equal(path, DocumentStore.ResolveInsideRoot(root, path));
    }

    [Fact]
    public void DroppedFiles_PreserveOrderAcrossFoldersAndDoNotScanTheirSiblings()
    {
        var other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
        var first = Path.Combine(other, "First.MARKDOWN");
        var second = Path.Combine(root, "Second.md");
        File.WriteAllText(first, "# First");
        File.WriteAllText(second, "# Second");
        File.WriteAllText(Path.Combine(root, "not-dropped.md"), "");
        var result = DocumentStore.SelectFiles([first, other, second, first, Path.Combine(root, "missing.md")]);
        Assert.Equal([first, second], result.Nodes.Select(n => n.Path));
        Assert.Equal(2, result.Warnings.Count);
        Assert.Equal(first, Assert.Single(DocumentStore.SelectFiles([first]).Nodes).Path);
    }

    [Fact]
    public async Task WordExport_CreatesEditableContentAndOnlyEmbedsLocalImages()
    {
        var file = Path.Combine(root, "draft.docx");
        var note = Path.Combine(root, "note.md");
        File.WriteAllText(note, "Old text");
        File.WriteAllBytes(Path.Combine(root, "pixel.png"), Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Wl6gwsAAAAASUVORK5CYII="));
        await WordExport.WriteAsync(file, """
            # Unsaved heading

            **Bold** [website](https://example.com) ![pixel](pixel.png) ![Remote illustration](https://example.invalid/never-load.png)

            | Name | Value |
            | --- | --- |
            | A | B |
            """, root, note);

        using var doc = WordprocessingDocument.Open(file, false);
        var main = doc.MainDocumentPart!;
        var body = Assert.IsType<Body>(main.Document?.Body);
        Assert.Empty(new OpenXmlValidator().Validate(doc));
        Assert.Contains("Unsaved heading", body.InnerText);
        Assert.Contains("Remote illustration", body.InnerText);
        Assert.Contains(body.Descendants<Run>(), r => r.InnerText == "Bold" && r.RunProperties?.Bold != null);
        Assert.Single(body.Descendants<Table>());
        Assert.Single(main.ImageParts);
        Assert.Equal("example.com", Assert.Single(main.HyperlinkRelationships).Uri.Host);
        Assert.Equal("Old text", File.ReadAllText(note));
    }

    [Fact]
    public async Task WordExport_RejectsLocalImageOutsideDocumentRoot()
    {
        var sub = Directory.CreateDirectory(Path.Combine(root, "sub")).FullName;
        await Assert.ThrowsAsync<IOException>(() => WordExport.WriteAsync(Path.Combine(root, "result.docx"),
            "![outside](../outside.png)", sub, Path.Combine(sub, "note.md")));
    }

    [Fact]
    public async Task HtmlExport_IsPortableWithEmbeddedImagesAndWorkingContentsLinks()
    {
        var notes = Directory.CreateDirectory(Path.Combine(root, "Notes")).FullName;
        var image = Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><circle r="4"/></svg>""");
        File.WriteAllBytes(Path.Combine(root, "local image.svg"), image);
        var output = Path.Combine(root, "page.html");
        await HtmlExport.WriteAsync(output, """
            # Cats & dogs

            ![Local](../local%20image.svg) ![Offline placeholder](https://example.invalid/no.png)

            ## Cats & dogs

            [Website](https://example.com/) and [another note](private.md).
            """, root, Path.Combine(notes, "Cats & dogs.md"), ReaderScheme.Ocean, true, false);

        var page = await File.ReadAllTextAsync(output);
        using var doc = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(page);
        Assert.Equal("Cats & dogs", doc.Title);
        Assert.Equal("Ocean", doc.DocumentElement!.GetAttribute("data-scheme"));
        Assert.Contains("[data-scheme=Ocean]", doc.QuerySelector("style")!.TextContent);
        var anchors = doc.QuerySelectorAll("nav a");
        Assert.Equal(2, anchors.Length);
        Assert.Equal(doc.QuerySelectorAll("h1,h2").Select(h => "#" + h.Id), anchors.Select(a => a.GetAttribute("href")));
        Assert.Equal("data:image/svg+xml;base64," + Convert.ToBase64String(image), Assert.Single(doc.Images).GetAttribute("src"));
        Assert.Contains("Offline placeholder", doc.Body!.TextContent);
        Assert.Null(doc.QuerySelector("base,script,link"));
        Assert.DoesNotContain("example.invalid", page);
        Assert.DoesNotContain("private.md", page);
        Assert.DoesNotContain(root, page);
        Assert.Equal("https://example.com/", doc.QuerySelector("a[href^='https']")!.GetAttribute("href"));
    }

    [Fact]
    public async Task HtmlExport_OmitsEmptyContentsAndRejectsImagesOutsideTheRoot()
    {
        var notes = Directory.CreateDirectory(Path.Combine(root, "notes")).FullName;
        var note = Path.Combine(notes, "draft.md");
        var output = Path.Combine(root, "draft.html");
        await HtmlExport.WriteAsync(output, "Just a paragraph.", notes, note, ReaderScheme.Classic, false, false);
        var saved = await File.ReadAllTextAsync(output);
        Assert.DoesNotContain("<nav", saved);
        await Assert.ThrowsAsync<IOException>(() => HtmlExport.WriteAsync(output, "![outside](../private.png)",
            notes, note, ReaderScheme.Classic, false, false));
        Assert.Equal(saved, await File.ReadAllTextAsync(output));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_PreservesUtf8PreambleAndLineEndings(bool bom)
    {
        var path = Path.Combine(root, "note.md");
        await File.WriteAllTextAsync(path, "# Original\r\n", new UTF8Encoding(bom));
        var file = await DocumentStore.ReadAsync(path);

        var saved = await DocumentStore.SaveAsync(file, "# Edited\r\n\r\nText\r\n");

        Assert.Equal("# Edited\r\n\r\nText\r\n", await File.ReadAllTextAsync(path));
        Assert.Equal(bom, (await File.ReadAllBytesAsync(path)).AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        Assert.Equal(saved.Text, (await DocumentStore.ReadAsync(path)).Text);
        Assert.Empty(Directory.GetFiles(root, "*.tmp"));
    }

    [Fact]
    public async Task Save_PreservesUtf16Encoding()
    {
        var path = Path.Combine(root, "unicode.md");
        await File.WriteAllTextAsync(path, "# Caf\u00e9\r\n", Encoding.Unicode);
        var file = await DocumentStore.ReadAsync(path);
        await DocumentStore.SaveAsync(file, "# R\u00e9sum\u00e9\r\n");
        var bytes = await File.ReadAllBytesAsync(path);
        Assert.True(bytes.AsSpan().StartsWith(Encoding.Unicode.GetPreamble()));
        Assert.Equal("# R\u00e9sum\u00e9\r\n", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Save_RefusesToOverwriteExternalChanges()
    {
        var path = Path.Combine(root, "note.md");
        await File.WriteAllTextAsync(path, "# Original");
        var file = await DocumentStore.ReadAsync(path);
        await File.WriteAllTextAsync(path, "# External edit");

        await Assert.ThrowsAsync<IOException>(() => DocumentStore.SaveAsync(file, "# My edit"));

        Assert.Equal("# External edit", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public void Render_UsesMatchingUniqueIdsAndIgnoresCodeFenceHeadings()
    {
        var rendered = MarkdownDocument.Render("# Intro\n\n## **Same** `code`\n\n## Same code\n\n```\n# Not a heading\n```");
        Assert.Equal(3, rendered.Headings.Count);
        Assert.Equal("Same code", rendered.Headings[1].Text);
        Assert.Equal(3, rendered.Headings.Select(h => h.Id).Distinct().Count());
        Assert.All(rendered.Headings, h => Assert.Contains($"id=\"{h.Id}\"", rendered.Html));
        Assert.Equal([1, 2, 2], rendered.Headings.Select(h => h.Level));
        Assert.Equal(2, rendered.Headings[1].Line);
    }

    [Fact]
    public void Render_DoesNotExecuteRawHtmlAndSupportsTables()
    {
        var rendered = MarkdownDocument.Render("<script>alert('no')</script>\n\n# Title\n\n| A | B |\n|---|---|\n| 1 | 2 |");
        Assert.DoesNotContain("<script>", rendered.Html);
        Assert.Contains("<table>", rendered.Html);
        Assert.Single(rendered.Headings);
    }

    [Fact]
    public void Formatting_WrapsSelectionAndSelectsPlaceholder()
    {
        Assert.Equal(new TextEdit("a **word** z", 4, 4), MarkdownFormatting.Wrap("a word z", 2, 4, "**", "**", "text"));
        Assert.Equal(new TextEdit("**text**", 2, 4), MarkdownFormatting.Wrap("", 0, 0, "**", "**", "text"));
    }

    [Fact]
    public void Formatting_CodeBlockStartsAndEndsOnItsOwnLine()
    {
        var edit = MarkdownFormatting.CodeBlock("before code after", 7, 4);
        Assert.Equal($"before {Environment.NewLine}```{Environment.NewLine}code{Environment.NewLine}```{Environment.NewLine} after", edit.Text);
        Assert.Contains("<pre><code>code", MarkdownDocument.Render(edit.Text).Html);
        Assert.Equal("code", edit.Text.Substring(edit.SelectionStart, edit.SelectionLength));
    }

    [Theory]
    [InlineData("one\ntwo\nthree", 1, 5, "- one\n- two\nthree")]
    [InlineData("one\r\ntwo\r\nthree", 0, 5, "- one\r\ntwo\r\nthree")]
    [InlineData("", 0, 0, "- ")]
    [InlineData("one\rtwo\rthree", 4, 3, "one\r- two\rthree")]
    [InlineData("one\r\ntwo\r\nthree", 1, 6, "- one\r\n- two\r\nthree")]
    public void Formatting_PrefixesWholeSelectedLines(string text, int start, int length, string expected)
    {
        Assert.Equal(expected, MarkdownFormatting.PrefixLines(text, start, length, "- ").Text);
    }

    public void Dispose() => Directory.Delete(root, true);
}
