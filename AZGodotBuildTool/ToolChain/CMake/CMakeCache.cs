using System.Security.Cryptography;
using System.Text.Json;

namespace AZGodotBuildTool;

internal sealed class CMakeCache
{
    private const string Stamp = "AZGodotBuildTool-configured.sha256";
    private const string Cache = "CMakeCache.txt";
    public string BuildDirectory { get; }
    public string Fingerprint { get; }
    private string StampPath => Path.Combine(BuildDirectory, Stamp);
    private string CachePath => Path.Combine(BuildDirectory, Cache);

    // Clean must not configure a compiler again. Remember which build tree a request selected.
    private static string SelectionPath(GodotProject project, BuildTarget target)
    {
        string key = Hash(new
        {
            target.PlatformName, target.Type, target.Configuration, target.Request,
            Architecture = target.Request.ExplicitArchitecture ? target.Architecture.Name : null,
            EnvironmentToolchain = target.Request.ToolchainFile == null ? Environment.GetEnvironmentVariable("CMAKE_TOOLCHAIN_FILE") : null,
            EnvironmentGenerator = target.Request.Generator == null ? Environment.GetEnvironmentVariable("CMAKE_GENERATOR") : null,
            EnvironmentCompiler = target.Request.Compiler == null ? Environment.GetEnvironmentVariable("CXX") : null
        });
        return Path.Combine(project.BuildDirectory, "native", project.ApiVersion, "selected", key[..16]);
    }

    public static void Select(GodotProject project, BuildTarget target, string key) =>
        FileUtilities.WriteIfChanged(SelectionPath(project, target), $"{target.Architecture.Name}\r\n{key}\r\n");

    public static (Architecture Architecture, string Key)? Selected(GodotProject project, BuildTarget target)
    {
        string path = SelectionPath(project, target);
        if (File.Exists(path) && File.ReadAllLines(path) is [string name, { Length: 16 } key] &&
            key.All(char.IsAsciiHexDigit) && Architecture.TryParse(name, out var arch) &&
            BuildPlatform.Get(target.Platform).Architectures.Contains(arch) &&
            (!target.Request.ExplicitArchitecture || arch == target.Architecture))
        {
            return (arch, key);
        }
        return null;
    }

    public static bool IsScoped(BuildTarget target) => target.Request.HasSelection ||
        new[] { "CMAKE_TOOLCHAIN_FILE", "CMAKE_GENERATOR", "CXX" }.Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)));

    public static string Identity(GodotProject project, BuildTarget target, IReadOnlyList<string> arguments, bool probe = false)
    {
        // Generator, compiler, SDK and toolchain switches cannot safely reuse a CMake tree.
        string[] variables = ["CMAKE_GENERATOR", "CMAKE_GENERATOR_PLATFORM", "CMAKE_GENERATOR_TOOLSET",
            "CMAKE_GENERATOR_INSTANCE", "CMAKE_TOOLCHAIN_FILE", "CXX", "CC", "CXXFLAGS", "LDFLAGS",
            .. BuildPlatform.Get(target.Platform).ToolChainVariables];
        string? toolchain = target.Request.ToolchainFile ?? Environment.GetEnvironmentVariable("CMAKE_TOOLCHAIN_FILE");
        const string prefix = "-DCMAKE_CXX_COMPILER=";
        string? compiler = arguments.FirstOrDefault(arg => arg.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..]
            ?? Environment.GetEnvironmentVariable("CXX");
        return Hash(new
        {
            Compiler = string.IsNullOrWhiteSpace(compiler) ? null : CMakeExecutor.FindOnPath(compiler),
            target.Key, target.Type, target.Configuration, project.ApiVersion, project.GodotCppSourceDir, target.Request, arguments,
            CMake = CMakeExecutor.Executable,
            CMakeWriteTime = File.GetLastWriteTimeUtc(CMakeExecutor.Executable),
            Environment = variables.Select(Environment.GetEnvironmentVariable).ToArray(),
            ToolchainFile = string.IsNullOrEmpty(toolchain) ? null : FileHash(Path.GetFullPath(toolchain, project.Root)),
            probe
        })[..16];
    }

    public CMakeCache(string build, string projectFile, GodotCppSDK? sdk = null)
    {
        BuildDirectory = build;
        if (sdk == null)
        {
            Fingerprint = Hash(new { build, Definition = FileHash(projectFile) });
            return;
        }
        // A change in an included SDK module can affect flags before the next build.
        string moduleDirectory = Path.Combine(sdk.SourceDirectory, "cmake");
        var modules = Directory.Exists(moduleDirectory)
            ? Directory.EnumerateFiles(moduleDirectory, "*.cmake", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false
            }).Order(StringComparer.Ordinal)
            : Enumerable.Empty<string>();
        Fingerprint = Hash(new
        {
            build,
            Definition = FileHash(projectFile),
            SDKProject = FileHash(Path.Combine(sdk.SourceDirectory, "CMakeLists.txt")),
            SDKModules = modules.Select(path => new { path, hash = FileHash(path) }),
            Api = FileHash(sdk.ApiFile)
        });
    }

    public bool IsCurrent() => File.Exists(CachePath) && File.Exists(StampPath) &&
        File.ReadLines(StampPath).FirstOrDefault() == Fingerprint;

    public bool Matches(CMakeFileApi.Reply environment) => File.ReadAllText(StampPath) == State(environment);

    public void Invalidate()
    {
        if (File.Exists(StampPath))
        {
            File.Delete(StampPath);
        }
    }

    public void Record(CMakeFileApi.Reply environment)
    {
        if (!File.Exists(CachePath))
        {
            throw new InvalidOperationException($"CMake did not produce '{CachePath}'.");
        }
        FileUtilities.WriteIfChanged(StampPath, State(environment));
    }

    private string State(CMakeFileApi.Reply environment) => Fingerprint + "\r\n" + Hash(new
    {
        environment.CompilerId, environment.CompilerPath, environment.CompilerVersion, environment.Generator,
        environment.GeneratorPlatform, environment.CompilerFrontend, environment.CompilerTarget, environment.TargetSystem,
        environment.TargetArchitecture, environment.CMakeVersion, environment.MultiConfig,
        CompilerWriteTime = environment.CompilerPath.Length == 0 ? default : File.GetLastWriteTimeUtc(environment.CompilerPath),
        CacheHash = FileHash(CachePath)
    });

    public static IEnumerable<string> ConfiguredTrees(GodotProject project, BuildTarget target)
    {
        var parent = BuildPaths.NativeDirectory(project, target);
        if (!Directory.Exists(parent))
        {
            yield break;
        }
        foreach (var dir in new DirectoryInfo(parent).EnumerateDirectories())
        {
            if ((dir.Attributes & FileAttributes.ReparsePoint) == 0 &&
                dir.Name.Length == 16 && dir.Name.All(char.IsAsciiHexDigit) &&
                File.Exists(Path.Combine(dir.FullName, Stamp)) && File.Exists(Path.Combine(dir.FullName, Cache)))
            {
                yield return dir.FullName;
            }
        }
    }

    private static string Hash(object inputs) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(inputs)));

    private static string? FileHash(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }
}
