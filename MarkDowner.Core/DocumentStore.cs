using System.Security.Cryptography;
using System.Text;

namespace MarkDowner.Core;

public sealed record DocumentNode(string Name, string Path, bool IsFolder, IReadOnlyList<DocumentNode> Children);
public sealed record FolderScan(IReadOnlyList<DocumentNode> Nodes, IReadOnlyList<string> Warnings);
public sealed record DocumentFile(string Path, string Text, Encoding Encoding, byte[] Preamble, byte[] Hash);

public static class DocumentStore
{
    public static bool IsMarkdown(string path) =>
        Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase) ||
        Path.GetExtension(path).Equals(".markdown", StringComparison.OrdinalIgnoreCase);

    public static FolderScan Scan(string root)
    {
        var warnings = new List<string>();
        return new FolderScan(ReadDirectory(Path.GetFullPath(root), warnings), warnings);
    }

    public static FolderScan SelectFiles(IEnumerable<string> paths)
    {
        var files = new List<DocumentNode>();
        var warnings = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            try
            {
                if (!Path.IsPathFullyQualified(path) || !IsMarkdown(path))
                    throw new IOException("Choose a local .md or .markdown file.");
                var full = ResolveInsideRoot(Path.GetPathRoot(path)!, path);
                if ((File.GetAttributes(full) & FileAttributes.Directory) != 0)
                    throw new IOException("Choose a Markdown file, not a folder.");
                if (seen.Add(full))
                    files.Add(new(Path.GetFileName(full), full, false, []));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warnings.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }
        return new(files, warnings);
    }

    private static IReadOnlyList<DocumentNode> ReadDirectory(string path, List<string> warnings)
    {
        var nodes = new List<DocumentNode>();
        try
        {
            foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos()
                         .OrderByDescending(e => e is DirectoryInfo)
                         .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    warnings.Add($"Skipped linked item: {entry.FullName}");
                    continue;
                }

                if (entry is DirectoryInfo)
                    nodes.Add(new(entry.Name, entry.FullName, true, ReadDirectory(entry.FullName, warnings)));
                else if (IsMarkdown(entry.Name))
                    nodes.Add(new(entry.Name, entry.FullName, false, []));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"Could not read {path}: {ex.Message}");
        }
        return nodes;
    }

    public static string ResolveInsideRoot(string root, string path)
    {
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var fullPath = Path.GetFullPath(path, fullRoot);
        var relative = Path.GetRelativePath(fullRoot, fullPath);
        if (Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("This link points outside the selected folder.");

        var current = fullRoot;
        foreach (var part in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked folders and files are not opened for safety.");
        }
        return fullPath;
    }

    public static async Task<DocumentFile> ReadAsync(string path)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        using var stream = new MemoryStream(bytes);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
        var text = await reader.ReadToEndAsync();
        var encoding = reader.CurrentEncoding;
        var preamble = encoding.GetPreamble();
        if (!bytes.AsSpan().StartsWith(preamble))
            preamble = [];
        return new(path, text, encoding, preamble, SHA256.HashData(bytes));
    }

    public static async Task<DocumentFile> SaveAsync(DocumentFile original, string text)
    {
        var current = await File.ReadAllBytesAsync(original.Path);
        if (!SHA256.HashData(current).AsSpan().SequenceEqual(original.Hash))
            throw new IOException("The file changed on disk. Your edits are still open. Copy them somewhere safe, then reopen the file to load its latest contents.");

        var encoded = original.Encoding.GetBytes(text);
        var bytes = new byte[original.Preamble.Length + encoded.Length];
        original.Preamble.CopyTo(bytes, 0);
        encoded.CopyTo(bytes, original.Preamble.Length);
        var temporary = original.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes);
            // Recheck after preparing the replacement, before changing the original.
            current = await File.ReadAllBytesAsync(original.Path);
            if (!SHA256.HashData(current).AsSpan().SequenceEqual(original.Hash))
                throw new IOException("The file changed while saving. Your edits have not been discarded.");
            File.Move(temporary, original.Path, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
        return original with { Text = text, Hash = SHA256.HashData(bytes) };
    }
}
