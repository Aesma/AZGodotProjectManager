using System.Text.Json;

namespace AZGodotBuildTool;

// Only follow references belonging to our query. Other clients and SDK targets
// can share this build tree, but their data must not be folded into our units.
internal static class CMakeFileApi
{
    private const string Client = "client-azgodotbuildtool";
    private const string Query = "query.json";
    private static readonly Dictionary<string, int> Requests = new()
    {
        ["codemodel"] = 2, ["toolchains"] = 1, ["cache"] = 2
    };

    internal sealed record Reply(string CompilerId, string CompilerPath, string CompilerVersion,
        string Generator, string GeneratorPlatform, IReadOnlyDictionary<string, string> Cache,
        IReadOnlyDictionary<string, JsonElement> Targets);

    public static bool WriteQuery(string build, string fingerprint)
    {
        string path = Path.Combine(build, ".cmake", "api", "v1", "query", Client, Query);
        string json = JsonSerializer.Serialize(new
        {
            client = new { fingerprint },
            requests = Requests.Select(pair => new { kind = pair.Key, version = pair.Value })
        });
        if (File.Exists(path) && File.ReadAllText(path) == json)
        {
            return false;
        }
        FileUtilities.WriteIfChanged(path, json);
        return true;
    }

    public static Reply ReadReply(string build, string source, BuildTarget target, CMakeTargetMap map, string fingerprint)
    {
        var folder = Path.Combine(build, ".cmake", "api", "v1", "reply");
        var indexFile = Directory.EnumerateFiles(folder, "index-*.json").Max(StringComparer.Ordinal)
            ?? throw new InvalidOperationException($"Missing CMake File API index in '{folder}'.");
        var index = ReadJson(indexFile);
        var generator = index.GetProperty("cmake").GetProperty("generator");
        var query = index.GetProperty("reply").GetProperty(Client).GetProperty(Query);
        if (query.GetProperty("client").GetProperty("fingerprint").GetString() != fingerprint)
        {
            throw new InvalidOperationException($"Stale CMake response for {target.Feature}.");
        }
        var responses = query.GetProperty("responses").EnumerateArray().ToArray();
        if (responses.Length != Requests.Count || responses.Any(item => item.TryGetProperty("error", out _)))
        {
            throw new InvalidOperationException($"Incomplete CMake File API reply in '{indexFile}'.");
        }

        JsonElement ReadObject(string kind)
        {
            var reference = responses.Single(item => Text(item, "kind") == kind);
            var obj = ReadReference(folder, reference);
            foreach (var item in new[] { reference, obj })
            {
                if (Text(item, "kind") != kind || item.GetProperty("version").GetProperty("major").GetInt32() != Requests[kind])
                {
                    throw new InvalidOperationException($"Unsupported CMake File API {kind} response.");
                }
            }
            return obj;
        }

        var compiler = ReadObject("toolchains").GetProperty("toolchains").EnumerateArray()
            .Single(tc => Text(tc, "language") == "CXX").GetProperty("compiler");
        var cache = ReadObject("cache").GetProperty("entries").EnumerateArray()
            .ToDictionary(e => Text(e, "name"), e => e.GetProperty("value").GetString() ?? "", StringComparer.Ordinal);
        var model = ReadObject("codemodel");
        var paths = model.GetProperty("paths");
        var comparer = BuildHostPlatform.Current.PathComparer;
        if (!comparer.Equals(Path.GetFullPath(Text(paths, "build")), build) ||
            !comparer.Equals(Path.GetFullPath(Text(paths, "source")), source))
        {
            throw new InvalidOperationException($"CMake File API paths disagree with '{source}' and '{build}'.");
        }
        var configs = model.GetProperty("configurations").EnumerateArray();
        var config = configs.SingleOrDefault(c => c.GetProperty("name").GetString() == target.Configuration);
        if (config.ValueKind == JsonValueKind.Undefined)
        {
            throw new InvalidOperationException($"Missing {target.Configuration} configuration in '{indexFile}'.");
        }
        var targets = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var reference in config.GetProperty("targets").EnumerateArray())
        {
            var name = Text(reference, "name");
            if (!map.Targets.TryGetValue(name, out var expected))
            {
                continue;
            }
            var item = ReadReference(folder, reference);
            if (Text(item, "name") != name || Text(item, "type") != expected.Kind ||
                Text(item, "id") != Text(reference, "id") || !targets.TryAdd(name, item))
            {
                throw new InvalidOperationException($"Mismatched or duplicate CMake target '{name}'.");
            }
        }
        foreach (var name in map.Targets.Keys)
        {
            if (!targets.ContainsKey(name))
            {
                throw new InvalidOperationException($"No CMake target '{name}' in {target.Configuration}.");
            }
        }
        return new Reply(Text(compiler, "id"), Text(compiler, "path"), Text(compiler, "version"),
            Text(generator, "name"), generator.TryGetProperty("platform", out var platform) ? platform.GetString() ?? "" : "",
            cache.AsReadOnly(), targets.AsReadOnly());
    }

    public static CompilationModel CreateModel(string source, string build, NativeBuildPlan plan, CMakeTargetMap map,
        Reply reply, ToolChainEnvironment environment)
    {
        var units = new List<CompileUnit>();
        foreach (var (name, target) in map.Targets)
        {
            var data = reply.Targets[name];
            var directory = Path.GetFullPath(Text(data.GetProperty("paths"), "build"), build);
            var groups = data.GetProperty("compileGroups");
            var found = new HashSet<string>(BuildHostPlatform.Current.PathComparer);
            foreach (var entry in data.GetProperty("sources").EnumerateArray())
            {
                var path = Path.GetFullPath(Text(entry, "path"), source);
                if (!target.Sources.TryGetValue(path, out var module))
                {
                    continue;
                }
                if (!found.Add(path) || !entry.TryGetProperty("compileGroupIndex", out var index) ||
                    !index.TryGetInt32(out int number) || number < 0 || number >= groups.GetArrayLength())
                {
                    throw new InvalidOperationException($"Invalid compile group for '{path}' in '{name}'.");
                }
                var group = groups[number];
                if (Text(group, "language") != "CXX")
                {
                    throw new InvalidOperationException($"Expected CXX for '{path}' in '{name}'.");
                }

                var includes = new List<string>();
                var systemIncludes = new List<string>();
                if (group.TryGetProperty("includes", out var dirs))
                {
                    foreach (var item in dirs.EnumerateArray())
                    {
                        bool system = item.TryGetProperty("isSystem", out var flag) && flag.GetBoolean();
                        (system ? systemIncludes : includes).Add(Text(item, "path"));
                    }
                }
                var compile = plan.GetCompileEnvironment(target.Product, module);
                var options = Values(group, "compileCommandFragments", "fragment");
                var unit = new CompileUnit(plan.Target, target.Product, module, path, directory,
                    includes.AsReadOnly(), systemIncludes.AsReadOnly(), Values(group, "defines", "define"),
                    compile.CppStandard, options, environment)
                {
                    BackendTarget = name,
                    BackendProjectDirectory = directory,
                    CommandFragments = options,
                    LanguageStandard = group.TryGetProperty("languageStandard", out var language)
                        ? Text(language, "standard") : null
                };
                var completed = environment.Complete(unit);
                ValidateUnit(completed, compile);
                units.Add(completed);
            }
            if (found.Count != target.Sources.Count)
            {
                var missing = target.Sources.Keys.Where(file => !found.Contains(file));
                throw new InvalidOperationException($"Missing CMake sources for '{name}': {string.Join(", ", missing)}.");
            }
        }
        return new CompilationModel(plan.Target, environment, units.AsReadOnly());
    }

    private static void ValidateUnit(CompileUnit unit, CppCompileEnvironment required)
    {
        if (unit.LanguageStandard is string level &&
            (!int.TryParse(level, out int actual) || actual == 98 ||
             (required.CppStandard != CppStandardVersion.Latest && actual < CMakeToolChain.StandardNumber(required.CppStandard))))
        {
            throw new InvalidOperationException(
                $"CMake selected C++{level} for '{unit.SourceFile}' in '{unit.BackendTarget}', expected {required.CppStandard}.");
        }
        if (required.ExportDefinition is string symbol && !unit.Definitions.Contains(symbol, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"Missing '{symbol}' for '{unit.SourceFile}' in '{unit.BackendTarget}'.");
        }

        foreach (var definition in required.Definitions)
        {
            // CMake removes a leading -D from target_compile_definitions.
            var value = definition.StartsWith("-D", StringComparison.Ordinal) ? definition[2..] : definition;
            if (value.Length != 0 && !unit.Definitions.Contains(value, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Missing definition '{value}' for '{unit.SourceFile}' in '{unit.BackendTarget}' ({unit.Target.Configuration}).");
            }
        }

        static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var directories = unit.IncludeDirectories.Concat(unit.SystemIncludeDirectories).Select(Normalize)
            .ToHashSet(BuildHostPlatform.Current.PathComparer);
        foreach (var path in required.IncludeDirectories)
        {
            if (!directories.Contains(Normalize(path)))
            {
                throw new InvalidOperationException($"Missing include '{path}' for '{unit.SourceFile}' in '{unit.BackendTarget}'.");
            }
        }
    }

    private static IReadOnlyList<string> Values(JsonElement group, string property, string key) =>
        group.TryGetProperty(property, out var entries)
            ? Array.AsReadOnly(entries.EnumerateArray().Select(item => item.GetProperty(key).GetString() ?? "")
                .Where(value => value.Length != 0).ToArray())
            : [];

    private static string Text(JsonElement entry, string field) =>
        entry.GetProperty(field).GetString() is { Length: > 0 } value ? value
            : throw new InvalidOperationException($"Empty CMake File API field '{field}'.");

    private static JsonElement ReadReference(string folder, JsonElement reference)
    {
        var name = Text(reference, "jsonFile");
        if (Path.GetFileName(name) != name || !name.EndsWith(".json", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Invalid CMake File API reference '{name}'.");
        }
        return ReadJson(Path.Combine(folder, name));
    }

    private static JsonElement ReadJson(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return document.RootElement.Clone();
    }
}
