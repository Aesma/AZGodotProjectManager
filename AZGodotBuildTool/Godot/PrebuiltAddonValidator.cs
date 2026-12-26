using System.Text;
using System.Text.Json;

namespace AZGodotBuildTool;

internal static class PrebuiltAddonValidator
{
    public static int Validate(GodotProject project, List<NativeLibrary> libraries, BuildTarget target,
        GodotCppSDK.BuildSettings? sdk = null)
    {
        var addons = new DirectoryInfo(Path.Combine(project.Root, "addons"));
        if (!addons.Exists)
        {
            return 0;
        }

        var sourceManifests = libraries.Select(l => l.Manifest).ToHashSet(BuildHostPlatform.Current.PathComparer);
        var godot = BuildPlatform.Get(target.Platform).Godot;
        var features = godot.GetFeatures(target, sdk ?? new GodotCppSDK.BuildSettings());

        int count = 0;
        foreach (var manifest in FindManifests(addons))
        {
            if (sourceManifests.Contains(manifest))
            {
                continue;
            }
            var relative = Path.GetRelativePath(addons.FullName, manifest).Replace('\\', '/');
            string addon = relative[..relative.IndexOf('/')];
            string context = $"addon '{addon}' ({target.Feature}, res://addons/{relative})";
            var (library, dependencies, editorOnly, _) = SelectLibrary(project.Root, manifest, features);
            if (target.Type == TargetType.Game && editorOnly)
            {
                continue;
            }
            if (library is null)
            {
                throw new InvalidOperationException($"{context}: no matching library mapping or autodetected library.");
            }
            if (!godot.LibraryExists(library))
            {
                throw new InvalidOperationException($"{context}: library file not found: {library}");
            }
            foreach (string dependency in dependencies)
            {
                if (!godot.LibraryExists(dependency))
                {
                    throw new InvalidOperationException($"{context}: dependency file not found: {dependency}");
                }
            }
            count++;
        }
        return count;
    }

    internal static IEnumerable<string> FindManifests(DirectoryInfo addons)
    {
        static bool IsIgnoredDirectory(DirectoryInfo directory) =>
            File.Exists(Path.Combine(directory.FullName, ".gdignore")) ||
            File.Exists(Path.Combine(directory.FullName, "project.godot"));

        if (IsIgnoredDirectory(addons))
        {
            yield break;
        }
        foreach (var addon in addons.EnumerateDirectories())
        {
            if (IsIgnoredDirectory(addon))
            {
                continue;
            }
            foreach (var file in addon.EnumerateFiles())
            {
                if (file.Extension.Equals(".gdextension", StringComparison.OrdinalIgnoreCase))
                {
                    yield return file.FullName;
                }
            }
        }
    }

    internal readonly record struct Selection(string? Library, string[] Dependencies, bool EditorOnly, bool HasEditorMapping);

    internal static Selection SelectLibrary(
        string root, string manifest, HashSet<string> features)
    {
        string section = "", prefix = "";
        var mappings = new Dictionary<string, string>(StringComparer.Ordinal);
        string[]? dependencies = null;
        bool hasEditorMapping = false;
        static bool IsEditorKey(string key) => key.Split('.').Any(tag => tag.Trim() is "editor" or "editor_hint" or "editor_runtime");
        string[] lines = File.ReadAllLines(manifest);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] is ';' or '#')
            {
                continue;
            }
            if (line[0] == '[')
            {
                int close = line.IndexOf(']');
                section = close >= 0 ? line[1..close] : "";
                continue;
            }
            int equals = line.IndexOf('=');
            if (equals < 0)
            {
                continue;
            }
            string key = line[..equals].Trim().Trim('"');
            if (section is "libraries" or "dependencies" && IsEditorKey(key))
            {
                hasEditorMapping = true;
            }
            // Dependencies use the first matching tag set, unlike the most-specific library.
            if (section == "dependencies" && dependencies is null && Matches(key.Split('.'), features))
            {
                var value = lines.Skip(i + 1).Prepend(line[(equals + 1)..])
                    .Where(part => !part.TrimStart().StartsWith(';') && !part.TrimStart().StartsWith('#'));
                dependencies = ReadDependencies(manifest, key, string.Join('\n', value));
                continue;
            }
            if (section != "libraries" && !(section == "configuration" && key == "autodetect_library_prefix"))
            {
                continue;
            }
            try
            {
                // ConfigFile strings may have a trailing comment, including after a quoted path.
                var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(line[(equals + 1)..]));
                if (!reader.Read() || reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException();
                }
                string value = reader.GetString()!;
                if (section == "libraries")
                {
                    mappings[key] = value;
                }
                else
                {
                    prefix = value;
                }
            }
            catch (JsonException)
            {
                throw new InvalidOperationException($"{manifest}: expected a quoted library path for '{key}'.");
            }
        }

        string directory = Path.GetDirectoryName(manifest)!;
        string Resolve(string path) => path.StartsWith("res://", StringComparison.Ordinal)
            ? Path.GetFullPath(path[6..], root) : Path.GetFullPath(path, directory);

        string[] required = dependencies?.Select(Resolve).ToArray() ?? [];
        bool editorOnly = prefix.Length == 0 && mappings.Count > 0 && mappings.Keys.All(IsEditorKey);
        Selection Result(string? library) => new(library, required, editorOnly, hasEditorMapping);

        // Godot picks the first entry with the highest number of matching tags.
        string? selected = BestMatch(mappings, features);
        if (!string.IsNullOrEmpty(selected))
        {
            return Result(Resolve(selected));
        }
        if (prefix.Length == 0)
        {
            return Result(null);
        }

        string search = Resolve(prefix);
        string folder = Directory.Exists(search) ? search : Path.GetDirectoryName(search)!;
        string stem = folder == search ? "" : Path.GetFileName(search);
        if (!Directory.Exists(folder))
        {
            return Result(null);
        }
        var candidates = Directory.EnumerateFiles(folder)
            .Where(file => Path.GetFileName(file).StartsWith(stem, StringComparison.OrdinalIgnoreCase))
            .Select(file => KeyValuePair.Create(Path.GetFileNameWithoutExtension(Path.GetFileName(file)[stem.Length..]), file));
        return Result(BestMatch(candidates, features, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string[] ReadDependencies(string manifest, string key, string value)
    {
        try
        {
            // Only read this dictionary, which may span lines and be followed by more mappings.
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(value), new JsonReaderOptions { AllowTrailingCommas = true });
            using var document = JsonDocument.ParseValue(ref reader);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException();
            }
            return document.RootElement.EnumerateObject().Select(property => property.Name).ToArray();
        }
        catch (JsonException error)
        {
            throw new InvalidOperationException($"{manifest}: expected a dependency dictionary for '{key}'.", error);
        }
    }

    private static bool Matches(string[] tags, HashSet<string> features) =>
        tags.All(tag => features.Contains(tag.Trim()));

    private static string? BestMatch(IEnumerable<KeyValuePair<string, string>> candidates, HashSet<string> features,
        StringSplitOptions options = StringSplitOptions.None)
    {
        string? best = null;
        int bestCount = 0;
        foreach (var (key, value) in candidates)
        {
            var tags = key.Split('.', options);
            if (tags.Length <= bestCount || !Matches(tags, features))
            {
                continue;
            }
            best = value;
            bestCount = tags.Length;
        }
        return best;
    }
}
