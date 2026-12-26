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

    // Refresh only entries for descriptors managed by this transaction. Godot loads this
    // cache before its editor filesystem scan, including during headless export.
    private void UpdateExtensionList(GodotProject project)
    {
        string cache = Path.Combine(project.Root, ".godot", "extension_list.cfg");
        var entries = File.Exists(cache) ? File.ReadAllLines(cache).ToList() : [];
        bool changed = false;
        foreach (var (path, change) in files)
        {
            if (!path.EndsWith(".gdextension", StringComparison.OrdinalIgnoreCase) ||
                Path.GetRelativePath(project.Root, path).StartsWith(".build" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }
            var resource = "res://" + Path.GetRelativePath(project.Root, path).Replace('\\', '/');
            if (change.Text == null)
            {
                changed |= entries.RemoveAll(line => line.Trim() == resource) != 0;
            }
            else if (!entries.Contains(resource))
            {
                entries.Add(resource);
                changed = true;
            }
        }
        if (changed)
        {
            Write(cache, entries);
        }
    }

    public void Apply(GodotProject project, Action? temporaryActivation = null)
    {
        UpdateExtensionList(project);
        var backups = new Dictionary<string, string?>(BuildHostPlatform.Current.PathComparer);
        string folder = Path.Combine(project.BuildDirectory, "deploy-" + Guid.NewGuid().ToString("N"));
        bool installed = false;
        Exception? failure = null;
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
            installed = true;
            temporaryActivation?.Invoke();
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            if (!installed || temporaryActivation != null)
            {
                // On a failed installation roll back everything. After a temporary Game
                // activation restore the editor, keeping the successfully built stage.
                var errors = new List<string>();
                foreach (var (path, backup) in backups.Reverse())
                {
                    if (installed && Path.GetRelativePath(project.Root, path).StartsWith(".build" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    try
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
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        errors.Add($"{path}: {error.Message}");
                    }
                }
                if (errors.Count != 0)
                {
                    throw new InvalidOperationException($"{failure?.Message} Deployment restore failed ({folder}): {string.Join(" | ", errors)}", failure);
                }
            }
            if (Directory.Exists(folder))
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
