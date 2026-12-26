using System.IO.Enumeration;
using System.Text;
using System.Text.Json;

namespace AZGodotBuildTool;

internal sealed class ExportValidator
{
    private readonly GodotProject project;
    private readonly BuildTarget target;
    private readonly string[] include;
    private readonly string[] exclude;
    private readonly bool embedded;
    private DateTime previousPackWrite;
    private bool IsBundle => target.Platform == DesktopPlatform.MacOS;
    private string PackPath
    {
        get
        {
            if (!IsBundle)
            {
                return embedded ? Output : Path.ChangeExtension(Output, ".pck");
            }
            // Godot uses the project name inside the bundle, independently of the .app filename.
            string resources = Path.Combine(Output, "Contents", "Resources");
            var packs = Directory.Exists(resources) ? Directory.GetFiles(resources, "*.pck") : [];
            return packs.Length switch
            {
                0 => Path.Combine(resources, Path.GetFileNameWithoutExtension(Output) + ".pck"),
                1 => packs[0],
                _ => throw new InvalidOperationException($"Multiple packs in '{resources}'.")
            };
        }
    }
    private readonly Dictionary<string, string> manifests = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> nativeFiles = new(BuildHostPlatform.Current.PathComparer);
    public string Output { get; }

    public ExportValidator(GodotProject project, BuildTarget target, string preset)
    {
        this.project = project;
        this.target = target;
        var settings = ReadPreset(Path.Combine(project.Root, "export_presets.cfg"), preset);
        var platform = settings.GetValueOrDefault("platform");
        string architecture = settings.GetValueOrDefault("binary_format/architecture", IsBundle ? "universal" : "x86_64");
        if (platform != (target.Platform == DesktopPlatform.Windows ? "Windows Desktop" :
                target.Platform == DesktopPlatform.MacOS ? "macOS" : "Linux") ||
            !Architecture.TryParse(architecture, out var arch) || arch != target.Architecture)
        {
            throw new InvalidOperationException($"Preset '{preset}' ({platform}, {architecture}) does not match {target.Key}.");
        }
        if (settings.GetValueOrDefault("custom_features", "").Split(',', StringSplitOptions.TrimEntries)
            .Any(tag => tag is "editor" or "editor_hint" or "editor_runtime" or "template" or "template_release" or "template_debug" or "debug" or "release"))
        {
            throw new InvalidOperationException($"Preset '{preset}' overrides reserved Godot build features.");
        }
        if (settings.GetValueOrDefault("encrypt_directory") == "true" || settings.GetValueOrDefault("encrypt_pck") == "true")
        {
            throw new InvalidOperationException("Cannot verify encrypted export contents.");
        }
        include = Filters("include_filter");
        exclude = Filters("exclude_filter");
        embedded = settings.GetValueOrDefault("binary_format/embed_pck") == "true";
        string path = settings.GetValueOrDefault("export_path", "");
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrEmpty(Path.GetFileName(path)))
        {
            throw new InvalidOperationException($"Preset '{preset}' requires an export_path.");
        }
        if (IsBundle && !path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ||
            !IsBundle && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Use an unpacked desktop export (.app on macOS) for native file verification.");
        }
        string fullPath = Path.GetFullPath(path.StartsWith("res://", StringComparison.Ordinal) ? path[6..] : path, project.Root);
        string directory = Path.GetDirectoryName(fullPath)!;
        // A single preset can be used for both configurations without sharing an output directory.
        if (!Path.GetFileName(directory).Equals(target.Configuration, StringComparison.OrdinalIgnoreCase))
        {
            directory = Path.Combine(directory, target.Configuration);
        }
        Output = Path.Combine(directory, Path.GetFileName(fullPath));

        string[] Filters(string key) => settings.GetValueOrDefault(key, "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private static Dictionary<string, string> ReadPreset(string path, string name)
    {
        var presets = new Dictionary<string, Dictionary<string, string>>();
        Dictionary<string, string>? current = null;
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.StartsWith('['))
            {
                var fields = line.Split(']')[0].Split('.');
                if (fields.Length < 2 || fields[0] != "[preset" || !int.TryParse(fields[1], out _))
                {
                    current = null;
                    continue;
                }
                string section = fields[1];
                if (!presets.TryGetValue(section, out current))
                {
                    presets.Add(section, current = []);
                }
                continue;
            }
            int equals = line.IndexOf('=');
            if (current == null || equals < 1 || line[0] is ';' or '#')
            {
                continue;
            }
            string key = line[..equals].Trim();
            if (key is "name" or "platform" or "binary_format/architecture" or "export_path" or "custom_features"
                or "include_filter" or "exclude_filter" or "binary_format/embed_pck" or "encrypt_directory" or "encrypt_pck")
            {
                string value = line[(equals + 1)..].Trim();
                var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(value));
                if (!reader.Read() || reader.TokenType is not (JsonTokenType.String or JsonTokenType.True or JsonTokenType.False))
                {
                    throw new InvalidOperationException($"{path}: invalid {key}.");
                }
                current[key] = reader.TokenType == JsonTokenType.String ? reader.GetString()! : reader.GetBoolean() ? "true" : "false";
            }
        }
        var matches = presets.Values.Where(p => p.GetValueOrDefault("name") == name).ToList();
        return matches.Count == 1 ? matches[0] :
            throw new InvalidOperationException($"{path}: expected one export preset named '{name}'.");
    }

    private string Relative(string path) => Path.GetRelativePath(project.Root, path).Replace('\\', '/');

    private static bool Matches(string[] patterns, string relative) => patterns.Any(pattern =>
        FileSystemName.MatchesSimpleExpression(pattern, relative, true) ||
        FileSystemName.MatchesSimpleExpression(pattern, "res://" + relative, true));

    public void CheckDeployment(NativeBuildPlan plan, BuildToolChain.Preparation? prepared)
    {
        if (plan.Target != target || target.Type != TargetType.Game ||
            plan.Products.Any(product => product.Modules.Any(module => plan.GetRules(module).Type != ModuleType.Runtime)))
        {
            throw new InvalidOperationException("Game export contains an invalid build plan.");
        }
        foreach (string input in plan.EditorInputs)
        {
            string relative = Relative(input);
            if (Path.IsPathRooted(relative) || relative.StartsWith("../", StringComparison.Ordinal))
            {
                continue;
            }
            IEnumerable<string> files = Directory.Exists(input)
                ? Directory.EnumerateFiles(input, "*", SearchOption.AllDirectories) : [input];
            foreach (string file in files)
            {
                string resource = Relative(file);
                if (!Matches(exclude, resource))
                {
                    string reason = Matches(include, resource) ? "included by include_filter" : "missing from exclude_filter";
                    throw new InvalidOperationException($"Editor-only resource '{resource}' is {reason}.");
                }
            }
        }

        var features = BuildPlatform.Get(target.Platform).Godot.GetFeatures(target, prepared?.SdkSettings ?? new());
        foreach (var product in plan.Deployment)
        {
            string manifest = product.Owner.Manifest;
            var (library, dependencies) = AddManifest(manifest);
            string artifact = prepared!.Artifacts![product];
            if (!DeploymentFiles.SameFileContents(artifact, library))
            {
                throw new InvalidOperationException($"Deployed library does not match the Game build: {library}");
            }
            var expected = plan.GetLinkEnvironment(product).RuntimeDependencies;
            if (dependencies.ExceptBy(expected.Select(Path.GetFileName), Path.GetFileName).Any() ||
                expected.Any(input => !dependencies.Any(dependency => Path.GetFileName(dependency) == Path.GetFileName(input) &&
                    DeploymentFiles.SameFileContents(input, dependency))))
            {
                throw new InvalidOperationException($"Incorrect runtime dependencies in '{manifest}'.");
            }
        }
        var addons = new DirectoryInfo(Path.Combine(project.Root, "addons"));
        if (addons.Exists)
        {
            foreach (string path in PrebuiltAddonValidator.FindManifests(addons))
            {
                var relative = Relative(path);
                if (manifests.ContainsKey(relative) || Matches(exclude, relative))
                {
                    continue;
                }
                AddManifest(path);
            }
        }
        CheckOutput(beforeExport: true);
        previousPackWrite = File.GetLastWriteTimeUtc(PackPath);

        (string Library, string[] Dependencies) AddManifest(string path)
        {
            string text = File.ReadAllText(path);
            string resource = Relative(path);
            var (library, dependencies, editorOnly, hasEditorMapping) =
                PrebuiltAddonValidator.SelectLibrary(project.Root, path, features);
            if (editorOnly)
            {
                throw new InvalidOperationException($"Exclude Editor-only extension '{resource}' in the export preset.");
            }
            if (library == null || Matches(exclude, resource) || hasEditorMapping)
            {
                throw new InvalidOperationException($"Invalid Game extension mapping: {path}");
            }
            manifests.Add(resource, text);
            foreach (string source in dependencies.Prepend(library))
            {
                string file = Path.GetFileName(source);
                if (!File.Exists(source) || plan.IsEditorInput(source) ||
                    (nativeFiles.TryGetValue(file, out string? other) && !DeploymentFiles.SameFileContents(other, source)))
                {
                    throw new InvalidOperationException($"Missing, conflicting or Editor-only Game file '{source}'.");
                }
                nativeFiles[file] = source;
            }
            return (library, dependencies);
        }
    }

    public void CheckPackage(NativeBuildPlan plan)
    {
        CheckOutput(beforeExport: false);
        if (File.GetLastWriteTimeUtc(PackPath) == previousPackWrite)
        {
            throw new InvalidOperationException($"Godot did not update the game pack: {PackPath}");
        }
        var packed = new HashSet<string>(StringComparer.Ordinal);
        var extensions = new HashSet<string>(StringComparer.Ordinal);
        ReadPack(PackPath, embedded, (path, readText) =>
        {
            string resource = Path.GetFullPath(path, project.Root);
            if (plan.IsEditorInput(resource) ||
                (Path.GetExtension(path) is ".remap" or ".import" && plan.IsEditorInput(Path.ChangeExtension(resource, null))) ||
                path.StartsWith(".build/", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(path).ToLowerInvariant() is ".dll" or ".dylib" or ".so")
            {
                throw new InvalidOperationException($"Unexpected native or Editor-only file in PCK: {path}");
            }
            if (path.EndsWith(".gdextension", StringComparison.OrdinalIgnoreCase))
            {
                if (!manifests.TryGetValue(path, out string? expected) || readText() != expected || !packed.Add(path))
                {
                    throw new InvalidOperationException($"Unexpected or changed extension in PCK: {path}");
                }
            }
            if (path == ".godot/extension_list.cfg")
            {
                foreach (string entry in readText().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!entry.StartsWith("res://", StringComparison.Ordinal) || !extensions.Add(entry[6..]))
                    {
                        throw new InvalidOperationException($"Invalid PCK extension entry: {entry}");
                    }
                }
            }
        });
        if (!packed.SetEquals(manifests.Keys) || !extensions.SetEquals(manifests.Keys))
        {
            throw new InvalidOperationException("Game deployment, PCK extensions and extension_list.cfg do not match.");
        }
        Console.WriteLine($"Verified {packed.Count} extensions and {nativeFiles.Count} native files.");
    }

    private void CheckOutput(bool beforeExport)
    {
        string directory = Path.GetDirectoryName(Output)!;
        var allowed = new HashSet<string>(nativeFiles.Keys, BuildHostPlatform.Current.PathComparer);
        if (IsBundle)
        {
            directory = Path.Combine(Output, "Contents", "Frameworks");
            if (!beforeExport)
            {
                string executable = Path.Combine(Output, "Contents", "MacOS", Path.GetFileNameWithoutExtension(PackPath));
                if (!File.Exists(executable) || !File.Exists(PackPath))
                {
                    throw new InvalidOperationException($"Missing macOS executable or PCK in '{Output}'.");
                }
            }
        }
        else if (!allowed.Add(Path.GetFileName(Output)) || (!embedded && !allowed.Add(Path.GetFileName(PackPath))))
        {
            throw new InvalidOperationException("Native file conflicts with game executable or PCK.");
        }
        if (Directory.Exists(directory))
        {
            foreach (string file in Directory.EnumerateFileSystemEntries(directory))
            {
                if (!allowed.Contains(Path.GetFileName(file)) || (File.GetAttributes(file) &
                        (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                {
                    throw new InvalidOperationException($"Unexpected file in game export directory: {file}");
                }
            }
        }
        if (beforeExport)
        {
            return;
        }
        foreach (string name in allowed)
        {
            string file = Path.Combine(directory, name);
            if (!File.Exists(file) || new FileInfo(file).Length == 0 ||
                nativeFiles.TryGetValue(name, out string? expected) && !DeploymentFiles.SameFileContents(expected, file))
            {
                throw new InvalidOperationException($"Missing or incorrect Game output: {file}");
            }
        }
    }

    // Godot pack versions 2–4. Only read the contents of descriptors and the extension list.
    private static void ReadPack(string path, bool embedded, Action<string, Func<string>> visit)
    {
        const uint magic = 0x43504447;
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream, Encoding.UTF8);
        long start = 0;
        if (embedded)
        {
            stream.Seek(-12, SeekOrigin.End);
            long length = reader.ReadInt64();
            if (reader.ReadUInt32() != magic || length <= 0 || length > stream.Length - 12)
            {
                throw new InvalidDataException($"Cannot locate embedded PCK: {path}");
            }
            start = stream.Length - 12 - length;
            stream.Position = start;
        }
        uint header = reader.ReadUInt32();
        uint version = reader.ReadUInt32();
        if (header != magic || version is not (2 or 3 or 4))
        {
            throw new InvalidDataException($"Unsupported PCK: {path}");
        }
        stream.Position += 12; // Engine version.
        uint packFlags = reader.ReadUInt32();
        if ((packFlags & ~2u) != 0)
        {
            throw new InvalidDataException($"Cannot verify encrypted or sparse PCK: {path}");
        }
        long fileBase = reader.ReadInt64();
        if (fileBase < 0 || fileBase > stream.Length - start)
        {
            throw new InvalidDataException($"Invalid PCK data offset: {path}");
        }
        if (version >= 3 || (packFlags & 2u) != 0)
        {
            fileBase += start;
        }
        long directoryOffset = version == 2 ? 96 : reader.ReadInt64();
        if (directoryOffset < 0 || directoryOffset > stream.Length - start - 4)
        {
            throw new InvalidDataException($"Invalid PCK directory offset: {path}");
        }
        stream.Position = start + directoryOffset;
        uint count = reader.ReadUInt32();
        for (uint i = 0; i < count; ++i)
        {
            int length = reader.ReadInt32();
            if (length <= 0 || length > 65536)
            {
                throw new InvalidDataException($"Invalid PCK entry in {path}");
            }
            string name = Encoding.UTF8.GetString(reader.ReadBytes(length)).TrimEnd('\0').Replace('\\', '/');
            if (name.StartsWith("res://", StringComparison.Ordinal))
            {
                name = name[6..];
            }
            long offset = reader.ReadInt64();
            long size = reader.ReadInt64();
            stream.Position += 16; // Entry checksum.
            uint flags = reader.ReadUInt32();
            if (flags != 0 || offset < 0 || size < 0 || offset > stream.Length - fileBase ||
                size > stream.Length - fileBase - offset || Path.IsPathRooted(name) || name.Split('/').Contains(".."))
            {
                throw new InvalidDataException($"Unverifiable PCK entry: {name}");
            }
            visit(name, () =>
            {
                if (size > int.MaxValue)
                {
                    throw new InvalidDataException($"Oversized extension metadata: {name}");
                }
                long position = stream.Position;
                stream.Position = fileBase + offset;
                string contents = Encoding.UTF8.GetString(reader.ReadBytes((int)size)).TrimStart('\uFEFF');
                stream.Position = position;
                return contents;
            });
        }
    }
}
