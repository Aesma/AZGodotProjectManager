using System.Security.Cryptography;
using System.Text;

namespace AZGodotBuildTool;

internal sealed class CMakeToolChain : BuildToolChain
{
    private const string ConfigurationStamp = "AZGodotBuildTool-configured.sha256";
    private const string CacheFile = "CMakeCache.txt";

    public override void Build(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir)
    {
        var build = GenerateAndConfigure(project, plan, godotCppSourceDir);
        string[] parallel = Environment.GetEnvironmentVariable("CMAKE_BUILD_PARALLEL_LEVEL") is null ? ["--parallel"] : [];
        CMakeExecutor.Run(project.Root, ["--build", build, "--config", plan.Target.Configuration, .. parallel]);
    }

    public override void Clean(GodotProject project, BuildTarget target)
    {
        var build = BuildPaths.NativeDirectory(project, target);
        // The legacy stamp permits cleaning but cannot establish a current configuration.
        if ((File.Exists(Path.Combine(build, ConfigurationStamp)) ||
             File.Exists(Path.Combine(build, "azbuild-configured.sha256"))) &&
            File.Exists(Path.Combine(build, CacheFile)))
        {
            CMakeExecutor.Run(project.Root, "--build", build, "--config", target.Configuration, "--target", "clean");
        }
    }

    public override IdeBuildSettings PrepareIde(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir)
    {
        var build = GenerateAndConfigure(project, plan, godotCppSourceDir);
        var target = plan.Target;
        GenerateBindings(project, target, build);

        // Each library has one IDE project, even if it also owns a merged deployment target.
        var libraries = plan.Products.Select(product => product.Owner).Distinct().ToArray();
        var modules = libraries.SelectMany(library => library.Modules).ToArray();
        var targetStandard = plan.GlobalCompileEnvironment.CppStandard;
        var requested = modules.Select(module => plan.GetCompileEnvironment(module).CppStandard)
            .Prepend(targetStandard);
        var options = ReadStandardOptions(build, target.Configuration, requested);

        var projects = new Dictionary<NativeLibrary, IdeProjectSettings>();
        foreach (var library in libraries)
        {
            var name = NativeBuildPlan.StandaloneName(library, libraries);
            string path = Path.Combine(build, $"{name}-{target.Configuration}.index");
            string[] index = File.ReadAllLines(path);
            if (index.Length != 4)
            {
                throw new InvalidOperationException($"Invalid CMake index settings in '{path}'.");
            }
            projects.Add(library, new IdeProjectSettings(name, index[0], index[1], index[2], index[3]));
        }

        var moduleSettings = modules.ToDictionary(module => module, module =>
        {
            var environment = plan.GetCompileEnvironment(module);
            return new IdeModuleSettings([.. environment.IncludeDirectories], [.. environment.Definitions],
                environment.CppStandard, options[environment.CppStandard]);
        });

        // The Windows toolchain check in the generated project requires MSVC.
        return new IdeBuildSettings(target, "MSVC", targetStandard, options[targetStandard],
            projects.AsReadOnly(), moduleSettings.AsReadOnly());
    }

    private static Dictionary<CppStandardVersion, string> ReadStandardOptions(string build, string config,
        IEnumerable<CppStandardVersion> requested)
    {
        var file = Path.Combine(build, $"AZGodotBuildTool-{config}.cppstd");
        var keys = requested.Distinct().ToDictionary(CppCompileEnvironment.StandardKey);
        var options = new Dictionary<CppStandardVersion, string>();
        if (!File.Exists(file))
        {
            throw new InvalidOperationException(
                $"Missing {config} C++ options for {string.Join(", ", keys.Keys)} in '{file}'.");
        }
        foreach (string line in File.ReadLines(file))
        {
            int separator = line.IndexOf('=');
            var key = separator < 0 ? line : line[..separator];
            var option = separator < 0 ? "" : line[(separator + 1)..];
            if (!keys.TryGetValue(key, out var standard) || !ValidOption(standard, option) ||
                !options.TryAdd(standard, option))
            {
                throw new InvalidOperationException($"Invalid or duplicate {config} C++ option for '{key}' in '{file}'.");
            }
        }
        foreach (var (key, standard) in keys)
        {
            if (!options.ContainsKey(standard))
            {
                throw new InvalidOperationException($"Missing {config} C++ option for {key} in '{file}'.");
            }
        }
        return options;

        static bool ValidOption(CppStandardVersion standard, string option) => standard switch
        {
            CppStandardVersion.Cpp17 => option is "/std:c++17" or "/std:c++latest",
            CppStandardVersion.Cpp20 => option is "/std:c++20" or "/std:c++latest",
            CppStandardVersion.Cpp23 => option is "/std:c++23" or "/std:c++23preview" or "/std:c++latest",
            CppStandardVersion.Latest => option == "/std:c++latest",
            _ => false
        };
    }

    public string GenerateProject(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir) =>
        CMakeProjectGenerator.WriteProject(project, plan, godotCppSourceDir);

    private string GenerateAndConfigure(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir) =>
        Configure(project, GenerateProject(project, plan, godotCppSourceDir), plan.Target);

    public string Configure(GodotProject project, string source, BuildTarget target)
    {
        var build = BuildPaths.NativeDirectory(project, target);
        var definition = File.ReadAllText(Path.Combine(source, "CMakeLists.txt"));
        // Configure before MSBuild opens the solution when source files or whole targets change.
        // Commit the fingerprint only after CMake succeeds so a failed configure is retried.
        var stamp = Path.Combine(build, ConfigurationStamp);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(definition)));
        if (!File.Exists(Path.Combine(build, CacheFile)) ||
            !File.Exists(stamp) || File.ReadAllText(stamp) != fingerprint)
        {
            var generator = target.Platform == DesktopPlatform.Windows ? new[] { "-A", "x64" } : ["-G", "Ninja"];
            CMakeExecutor.Run(project.Root, ["-S", source, "-B", build, .. generator, $"-DAZGODOTBUILDTOOL_GODOT_CPP={project.GodotCppSourceDir}"]);
            FileUtilities.WriteIfChanged(stamp, fingerprint);
        }
        return build;
    }

    public void GenerateBindings(GodotProject project, BuildTarget target, string build)
    {
        CMakeExecutor.Run(project.Root, "--build", build, "--config", target.Configuration, "--target", "generate_bindings");
    }
}
