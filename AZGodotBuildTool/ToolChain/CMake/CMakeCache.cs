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

    public CMakeCache(GodotProject project, BuildTarget target, GodotCppSDK sdk, string projectFile, IReadOnlyList<string> arguments)
    {
        // Generator, compiler, SDK and toolchain switches cannot safely reuse a CMake tree.
        string[] variables = ["CMAKE_GENERATOR", "CMAKE_GENERATOR_PLATFORM", "CMAKE_GENERATOR_TOOLSET",
            "CMAKE_GENERATOR_INSTANCE", "CMAKE_TOOLCHAIN_FILE", "CXX", "CC", "CXXFLAGS", "LDFLAGS"];
        string? toolchain = Environment.GetEnvironmentVariable("CMAKE_TOOLCHAIN_FILE");
        var identity = Hash(new
        {
            target.Key, target.Configuration, project.ApiVersion, sdk.SourceDirectory, arguments,
            CMakeExecutor.Executable,
            CMakeWriteTime = File.GetLastWriteTimeUtc(CMakeExecutor.Executable),
            Environment = variables.Select(Environment.GetEnvironmentVariable).ToArray(),
            ToolchainFile = string.IsNullOrEmpty(toolchain) ? null : FileHash(Path.GetFullPath(toolchain, project.Root))
        });
        BuildDirectory = Path.Combine(BuildPaths.NativeDirectory(project, target), identity[..16]);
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
            identity,
            Definition = FileHash(projectFile),
            SDKProject = FileHash(Path.Combine(sdk.SourceDirectory, "CMakeLists.txt")),
            SDKModules = modules.Select(path => new { path, hash = FileHash(path) }),
            Api = FileHash(sdk.ApiFile)
        });
    }

    public bool IsCurrent() => File.Exists(CachePath) && File.Exists(StampPath) &&
        File.ReadLines(StampPath).FirstOrDefault() == Fingerprint;

    public bool Matches(ToolChainEnvironment environment) => File.ReadAllText(StampPath) == State(environment);

    public void Invalidate()
    {
        if (File.Exists(StampPath))
        {
            File.Delete(StampPath);
        }
    }

    public void Record(ToolChainEnvironment environment)
    {
        if (!File.Exists(CachePath))
        {
            throw new InvalidOperationException($"CMake did not produce '{CachePath}'.");
        }
        FileUtilities.WriteIfChanged(StampPath, State(environment));
    }

    private string State(ToolChainEnvironment environment) => Fingerprint + "\r\n" + Hash(new
    {
        environment.CompilerId, environment.CompilerPath, environment.CompilerVersion, environment.Generator,
        CompilerWriteTime = File.GetLastWriteTimeUtc(environment.CompilerPath),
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
