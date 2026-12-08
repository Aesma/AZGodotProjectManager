using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AZGodotBuildTool;

internal sealed record GodotApiRange(int Major, int MinMinor, int MaxMinor)
{
    public static GodotApiRange Supported { get; } = Load();
    public bool Contains(Version version) => version.Major == Major && version.Minor >= MinMinor && version.Minor <= MaxMinor;
    public override string ToString() => $"{Major}.{MinMinor}–{Major}.{MaxMinor}";

    private static GodotApiRange Load()
    {
        using var stream = typeof(GodotApiRange).Assembly.GetManifestResourceStream("godot_api_range.json")!;
        return JsonSerializer.Deserialize<GodotApiRange>(stream)!;
    }
}

internal sealed record GodotProject(string Root, string? BuildToolPath, string GodotCppSourceDir, string ApiVersion)
{
    public string BuildDirectory => Path.Combine(Root, ".build");
}

internal sealed record NativeLibrary(string Name, string Destination, bool IsAddon,
    List<NativeModule> Modules)
{
    public IEnumerable<string> Headers => Modules.SelectMany(module => module.Headers);
    public IEnumerable<string> Sources => Modules.SelectMany(module => module.Sources);
    public static NativeLibrary FromDirectory(string directory, bool addon)
    {
        string name = Path.GetFileName(directory);
        return new(name, directory, addon, []);
    }

    public string Symbol => $"{Name}_init";
    public string Manifest => Path.Combine(Destination, Name + ".gdextension");
    public static string BinaryFolder(BuildTarget target)
    {
        string platform = target.Platform == DesktopPlatform.Windows && target.Architecture == "x86_64"
            ? "Win64" : target.Key;
        return "Binaries/" + platform;
    }
    public string BinaryName(BuildTarget target) => Name + target.Suffix;
    public string RegistrationFile(GodotProject project) =>
        Path.Combine(project.BuildDirectory, "generated", Name, "register_types.cpp");
}

internal static class ProjectDiscovery
{
    public static GodotProject Find(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            string settings = Path.Combine(dir.FullName, "project.godot");
            if (File.Exists(settings))
            {
                return ReadProject(dir.FullName, settings);
            }
        }
        throw new InvalidOperationException($"No project.godot found in '{start}' or its parents.");
    }

    private static GodotProject ReadProject(string root, string settings)
    {
        string? buildToolPath = null;
        string godotCppSourceDir = Path.Combine(root, ".build", "godot-cpp");
        string section = "";
        string? apiVersion = null;
        using var file = File.OpenText(settings);
        while (file.ReadLine() is string raw)
        {
            string line = raw.Trim();
            if (line.StartsWith('['))
            {
                section = line.Split(';', 2)[0].TrimEnd();
                continue;
            }
            var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2)
            {
                continue;
            }
            if (section == "[application]" && pair[0] == "config/features")
            {
                apiVersion = ReadApiVersion(pair[1], file, settings);
            }
            if (section != "[AZGodotBuildTool]" || pair[0] is not ("tool_path" or "godot_cpp_path"))
            {
                continue;
            }
            try
            {
                // Read just the quoted value. Godot also allows a comment after it.
                var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(pair[1]));
                if (!reader.Read() || reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException();
                }
                string value = reader.GetString()!;
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new JsonException();
                }
                string path = Path.GetFullPath(value, root);
                if (pair[0] == "tool_path")
                {
                    buildToolPath = path;
                }
                else
                {
                    godotCppSourceDir = path;
                }
            }
            catch (JsonException)
            {
                throw new InvalidOperationException($"{settings}: [AZGodotBuildTool] {pair[0]} expects a quoted path.");
            }
        }
        if (apiVersion is null)
        {
            throw new InvalidOperationException(
                $"{settings}: [application] config/features must contain a Godot version ({GodotApiRange.Supported}).");
        }
        return new(root, buildToolPath, godotCppSourceDir, apiVersion);
    }

    private static string? ReadApiVersion(string value, TextReader file, string settings)
    {
        // A PackedStringArray can span lines. Read only its quoted values, ignoring comments.
        const string tokens = """[;#].*|"(?:\\.|[^"\\])*"|[)\]]""";
        for (string? line = value; line is not null; line = file.ReadLine())
        {
            foreach (Match match in Regex.Matches(line, tokens))
            {
                string token = match.Value;
                if (token is ")" or "]")
                {
                    return null;
                }
                if (token[0] != '"' || !Version.TryParse(token[1..^1], out var version) || version.Revision >= 0)
                {
                    continue;
                }
                if (!GodotApiRange.Supported.Contains(version))
                {
                    throw new InvalidOperationException(
                        $"{settings}: Godot {version} is outside the supported range {GodotApiRange.Supported}.");
                }
                return version.ToString(2);
            }
        }
        return null;
    }

    public static List<NativeLibrary> DiscoverLibraries(GodotProject project)
    {
        var result = new List<NativeLibrary>();
        Discover(project.Root, false, result);
        var addons = Path.Combine(project.Root, "addons");
        string[] addonDirectories = Directory.Exists(addons)
            ? Directory.GetDirectories(addons).Order(StringComparer.Ordinal).ToArray()
            : [];
        foreach (string addon in addonDirectories)
        {
            Discover(addon, true, result);
        }

        var errors = new List<string>();
        var invalidNames = result
            .Where(library => !Regex.IsMatch(library.Name, @"\A[A-Za-z][A-Za-z0-9_]*\z"))
            .Select(library => $"  '{library.Name}' ({library.Destination})")
            .ToArray();
        if (invalidNames.Length > 0)
        {
            errors.Add("Native library names must start with an ASCII letter and contain only ASCII letters, digits, or underscores."
                + Environment.NewLine + string.Join(Environment.NewLine, invalidNames));
        }
        errors.AddRange(DuplicateNameErrors("addon", addonDirectories));
        foreach (var library in result)
        {
            errors.AddRange(DuplicateNameErrors("module", library.Modules.Select(module => module.Root)));
        }
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        }
        return result;
    }

    private static IEnumerable<string> DuplicateNameErrors(string kind, IEnumerable<string> directories)
    {
        foreach (var group in directories.GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() > 1)
            {
                yield return $"Duplicate {kind} name '{group.Key}' (case-insensitive):{Environment.NewLine}  "
                    + string.Join(Environment.NewLine + "  ", group);
            }
        }
    }

    private static void Discover(string directory, bool addon, List<NativeLibrary> libraries)
    {
        var source = Path.Combine(directory, "Source");
        if (!Directory.Exists(source))
        {
            return;
        }
        var modules = Directory.GetDirectories(source).Order(StringComparer.Ordinal).ToArray();
        if (modules.Length == 0)
        {
            return;
        }
        var library = NativeLibrary.FromDirectory(directory, addon);
        foreach (string directoryPath in modules)
        {
            var module = new NativeModule(directoryPath);
            foreach (string file in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories)
                         .Order(StringComparer.Ordinal))
            {
                switch (Path.GetExtension(file).ToLowerInvariant())
                {
                    case ".h":
                    case ".hh":
                    case ".hpp":
                    case ".hxx":
                        module.Headers.Add(file);
                        break;
                    case ".cpp":
                    case ".cc":
                    case ".cxx":
                        module.Sources.Add(file);
                        break;
                }
            }
            library.Modules.Add(module);
        }
        libraries.Add(library);
    }
}
