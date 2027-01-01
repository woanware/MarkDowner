using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using MarkDowner.Core;
using Microsoft.UI.Xaml;

namespace MarkDowner.ViewModels;

public sealed partial class ExplorerItem
{
    public string Name { get; }
    public string Path { get; }
    public bool IsFolder { get; }
    public string Glyph => IsFolder ? "\uE8B7" : "\uE8A5";
    public bool IsExpanded { get; }
    public ObservableCollection<ExplorerItem> Children { get; }

    public ExplorerItem(DocumentNode node, string filter = "")
    {
        Name = node.Name;
        Path = node.Path;
        IsFolder = node.IsFolder;
        IsExpanded = filter.Length > 0;
        Children = new(node.Children
            .Where(n => Matches(n, filter))
            .Select(n => new ExplorerItem(n, filter)));
    }

    public static bool Matches(DocumentNode node, string filter) =>
        filter.Length == 0 || node.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
        node.Children.Any(c => Matches(c, filter));
}

public sealed partial class SectionItem(Heading heading)
{
    public Heading Heading { get; } = heading;
    public string Text => Heading.Text;
    public Thickness Indent => new((Heading.Level - 1) * 12, 0, 0, 0);
}

public partial class MainPageViewModel : ObservableObject
{
    private string sourceText = "";
    private string savedText = "";
    private string lineEnding = Environment.NewLine;
    private IReadOnlyList<DocumentNode> nodes = [];

    public ObservableCollection<ExplorerItem> Files { get; } = [];
    public ObservableCollection<SectionItem> Sections { get; } = [];

    [ObservableProperty] public partial string FolderName { get; set; } = "Your workspace";
    [ObservableProperty] public partial string RootPath { get; set; } = "";
    [ObservableProperty] public partial string DocumentName { get; set; } = "A little space for your ideas.";
    [ObservableProperty] public partial string DocumentPath { get; set; } = "Open a folder or drop Markdown files to start reading.";
    [ObservableProperty] public partial string Status { get; set; } = "Ready when you are";
    [ObservableProperty] public partial string DocumentStats { get; set; } = "Markdown, without the distractions";
    [ObservableProperty] public partial string FileSummary { get; set; } = "LOCAL MARKDOWN";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool HasDocument { get; set; }
    [ObservableProperty] public partial bool IsEditing { get; set; }
    [ObservableProperty] public partial bool IsDirty { get; set; }
    [ObservableProperty] public partial bool ShowContents { get; set; } = true;
    [ObservableProperty] public partial bool ShowExplorer { get; set; } = true;
    [ObservableProperty] public partial bool LeftAlignPreview { get; set; }

    public string SourceText
    {
        get => sourceText;
        set
        {
            value = value.ReplaceLineEndings(lineEnding);
            if (SetProperty(ref sourceText, value))
            {
                IsDirty = value != savedText;
                var words = Regex.Matches(value, @"\S+").Count;
                DocumentStats = $"{words:N0} words  /  {Math.Max(1, (int)Math.Ceiling(words / 220.0))} min read";
            }
        }
    }

    public void Open(DocumentFile file, string? workspaceRoot)
    {
        lineEnding = MarkdownFormatting.GetLineEnding(file.Text);
        savedText = file.Text;
        SourceText = file.Text;
        IsDirty = false;
        HasDocument = true;
        IsEditing = false;
        DocumentName = System.IO.Path.GetFileName(file.Path);
        DocumentPath = workspaceRoot is null ? file.Path : System.IO.Path.GetRelativePath(workspaceRoot, file.Path);
        Status = "View mode";
    }

    public void MarkSaved(string text)
    {
        savedText = text;
        IsDirty = SourceText != savedText;
        Status = IsDirty ? "New edits not yet saved" : "All changes saved";
    }

    public void SetFiles(IReadOnlyList<DocumentNode> newNodes, string filter)
    {
        nodes = newNodes;
        FilterFiles(filter);
        FileSummary = $"{CountFiles(nodes):N0} MARKDOWN FILES";
    }

    public void FilterFiles(string filter)
    {
        Files.Clear();
        foreach (var node in nodes.Where(n => ExplorerItem.Matches(n, filter.Trim())))
            Files.Add(new(node, filter.Trim()));
    }

    private static int CountFiles(IReadOnlyList<DocumentNode> items) =>
        items.Sum(n => n.IsFolder ? CountFiles(n.Children) : 1);
}
