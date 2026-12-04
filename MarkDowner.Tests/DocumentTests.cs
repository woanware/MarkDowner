using System.Text;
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
