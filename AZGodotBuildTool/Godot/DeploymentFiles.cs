using System.Security.Cryptography;

namespace AZGodotBuildTool;

// Validate every input before changing the project's loadable extensions.
internal sealed class DeploymentFiles
{
    private sealed record Change(string? Source = null, string? Text = null);
    private readonly Dictionary<string, Change> files = new(BuildHostPlatform.Current.PathComparer);

    public void Copy(string source, string path)
    {
        if (!File.Exists(source))
        {
            throw new FileNotFoundException($"Missing deployment input: {source}", source);
        }
        files[Path.GetFullPath(path)] = new(Source: source);
    }

    public void Write(string path, IEnumerable<string> lines) =>
        files[Path.GetFullPath(path)] = new(Text: string.Join("\r\n", lines) + "\r\n");

    public void Delete(string path) => files.TryAdd(Path.GetFullPath(path), new());

    public void Apply(GodotProject project)
    {
        var backups = new Dictionary<string, string?>(BuildHostPlatform.Current.PathComparer);
        string folder = Path.Combine(project.BuildDirectory, "deploy-" + Guid.NewGuid().ToString("N"));
        bool keepBackups = false;
        try
        {
            // An old deployed dependency can also be an input to a new product.
            foreach (var (path, change) in files.OrderBy(pair => pair.Value is { Source: null, Text: null }))
            {
                bool exists = File.Exists(path);
                bool unchanged = change switch
                {
                    { Source: not null } => SameFileContents(change.Source, path),
                    { Text: not null } => exists && File.ReadAllText(path) == change.Text,
                    _ => !exists
                };
                if (unchanged)
                {
                    continue;
                }
                string? backup = null;
                if (exists)
                {
                    Directory.CreateDirectory(folder);
                    backup = Path.Combine(folder, backups.Count.ToString());
                    File.Copy(path, backup);
                }
                if (change.Source is not null)
                {
                    InstallBinary(change.Source, path);
                }
                else if (change.Text is not null)
                {
                    FileUtilities.WriteIfChanged(path, change.Text);
                }
                else
                {
                    File.Delete(path);
                }
                backups.Add(path, backup);
            }
        }
        catch
        {
            keepBackups = true;
            foreach (var (path, backup) in backups.Reverse())
            {
                if (backup is null)
                {
                    File.Delete(path);
                }
                else
                {
                    InstallBinary(backup, path);
                }
            }
            keepBackups = false;
            throw;
        }
        finally
        {
            if (!keepBackups && Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    public static bool SameFileContents(string source, string destination)
    {
        if (!File.Exists(source) || !File.Exists(destination) || new FileInfo(source).Length != new FileInfo(destination).Length)
        {
            return false;
        }
        using var from = File.OpenRead(source);
        using var to = File.OpenRead(destination);
        return SHA256.HashData(from).AsSpan().SequenceEqual(SHA256.HashData(to));
    }

    private static void InstallBinary(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(source, temporary);
            File.Move(temporary, destination, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
