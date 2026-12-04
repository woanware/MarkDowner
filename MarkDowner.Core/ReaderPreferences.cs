namespace MarkDowner.Core;

public enum ReaderScheme { Classic, Graphite, Ocean, Amber, Forest, Rose, Iris }

public sealed class ReaderPreferences(string directory)
{
    private readonly string path = Path.Combine(directory, "reader-scheme.txt");

    public ReaderScheme Load()
    {
        string name;
        try { name = File.ReadAllText(path).Trim(); }
        catch (FileNotFoundException) { return ReaderScheme.Classic; }
        catch (DirectoryNotFoundException) { return ReaderScheme.Classic; }

        if (Enum.IsDefined(typeof(ReaderScheme), name))
            return Enum.Parse<ReaderScheme>(name);
        throw new InvalidDataException("The saved Markdown colour scheme is not recognised. Choose a scheme in the title bar to replace it.");
    }

    public void Save(ReaderScheme scheme)
    {
        if (!Enum.IsDefined(scheme))
            throw new ArgumentOutOfRangeException(nameof(scheme));
        Directory.CreateDirectory(directory);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, scheme.ToString());
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
