namespace AZGodotBuildTool;

internal static class Program
{
    private static readonly string Usage = $"""
        AZGodotBuildTool generate [--ide vs|cmake] [--platform windows|linux|macos] [--arch x64|arm64] [--config debug|release]
        AZGodotBuildTool build|clean|rebuild [--platform windows|linux|macos] [--arch x64|arm64] [--config debug|release]
        All commands also accept -Platform=Windows|Linux|MacOS -Arch=x64|x86_64|arm64 -Config=Debug|Release.
        generate also accepts -VisualStudio, -CMakefile and -ProjectFileFormat=VisualStudio|CMake.
        Repeat or mix format options to generate each requested format once. Visual Studio requires native Windows.
        Without an explicit format, generate uses Visual Studio on native Windows and CMake otherwise.
        Run from a Godot project or any of its subdirectories.
        Godot {GodotApiRange.Supported}. The C++ API follows [application] config/features in project.godot.
        Builds default to the current OS and architecture.
        Windows x64 uses MSVC. Linux and macOS (x64/arm64) use Ninja and a native C++ compiler.
        Generate a foreign CMake project on any host. Build on the matching platform with its SDK.
        In project.godot, [AZGodotBuildTool] tool_path and godot_cpp_path are relative to the project root
        or absolute. Defaults: the current tool and <project>/.build/godot-cpp.
        Declare ordinary GDCLASS types in module headers under Source/<module> or
        addons/<addon>/Source/<module>. The default configuration is debug.
        """;

    private static int Main(string[] args)
    {
        string? command = args is ["build" or "clean" or "rebuild" or "generate", ..] ? args[0] : null;
        var options = new BuildToolOptions(command);
        var arguments = args.AsSpan(command is null ? 0 : 1);
        try
        {
            if (!CommandLineArguments.ApplyTo(arguments, options))
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }
            if (options.Help)
            {
                Console.WriteLine(Usage);
                return 0;
            }

            var target = ParseOptions(options);
            bool generateVs = options.Formats.Contains(ProjectFileFormat.VisualStudio);
            bool generateCMake = options.Formats.Contains(ProjectFileFormat.CMake);
            var project = ProjectDiscovery.Find(Environment.CurrentDirectory);
            Directory.CreateDirectory(project.BuildDirectory);
            using var buildLock = new FileStream(Path.Combine(project.BuildDirectory, "build.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            Console.WriteLine($"Project: {project.Root} ({target.Configuration}, {target.Key}, Godot API {project.ApiVersion})");
            if (command == "clean")
            {
                Clean(project, target);
                return 0;
            }
            var libraries = ProjectDiscovery.DiscoverLibraries(project);
            int prebuilt = command is "build" or "rebuild"
                ? PrebuiltAddonValidator.Validate(project, libraries, target) : 0;
            if (libraries.Count == 0)
            {
                if (generateVs)
                {
                    NativeBuilder.GenerateIde(project, libraries, null, target, new VisualStudioProjectGenerator());
                }
                if (generateCMake)
                {
                    var emptyPlan = NativeBuildPlan.Create(project, libraries, target);
                    NativeBuilder.GenerateCMake(project, emptyPlan, project.GodotCppSourceDir);
                }
                else if (command == "rebuild")
                {
                    Clean(project, target);
                }
                Console.WriteLine(prebuilt == 0
                    ? "No native modules found."
                    : $"Prebuilt extensions ready: {prebuilt} ({target.Feature}).");
                return 0;
            }
            string godotCppSourceDir = target.IsNative ? GetGodotCppSourceDir(project) : project.GodotCppSourceDir;
            ExtensionManifest.CheckDestinations(libraries);
            if (generateVs)
            {
                NativeBuilder.GenerateIde(project, libraries, godotCppSourceDir, target, new VisualStudioProjectGenerator());
                if (generateCMake)
                {
                    // VS prepares both configurations, including the requested CMake project.
                    string source = BuildPaths.CMakeDirectory(project, target);
                    Console.WriteLine($"CMake project: {Path.Combine(source, "CMakeLists.txt")}");
                }
                return 0;
            }
            var plan = NativeBuildPlan.Create(project, libraries, target);
            RegistrationGenerator.Generate(project, libraries, plan);
            if (command == "generate")
            {
                NativeBuilder.GenerateCMake(project, plan, godotCppSourceDir);
                return 0;
            }
            var conflicts = ExtensionManifest.FindLayoutConflicts(project, libraries, plan.Deployment, target);
            if (command == "rebuild")
            {
                NativeBuilder.Clean(project, target);
            }
            NativeBuilder.Build(project, plan, godotCppSourceDir);
            ExtensionManifest.Deploy(project, plan, conflicts);
            return 0;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException
                                     or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"AZGodotBuildTool: {e.Message}");
            return 1;
        }
    }

    private static BuildTarget ParseOptions(BuildToolOptions options)
    {
        var platform = options.Platform ?? BuildHostPlatform.Current.Platform;
        var buildPlatform = BuildPlatform.Get(platform);
        var target = new BuildTarget(platform, options.Architecture ?? buildPlatform.DefaultArchitecture,
            options.Configuration);
        buildPlatform.ValidateTarget(target);

        var formats = options.Formats;
        if (options.Command == "generate" && formats.Count == 0)
        {
            formats.Add(target.IsNative
                ? BuildHostPlatform.Current.DefaultProjectFileFormat : ProjectFileFormat.CMake);
        }
        if (!target.IsNative && !formats.SetEquals([ProjectFileFormat.CMake]))
        {
            throw new InvalidOperationException(
                $"Use generate --ide cmake for {target.Key} on this host; build or clean on {target.Key}.");
        }
        if (formats.Contains(ProjectFileFormat.VisualStudio) && !buildPlatform.SupportsVisualStudio)
        {
            throw new InvalidOperationException("--ide vs requires Windows. Use --ide cmake for this target.");
        }
        return target;
    }

    private static void Clean(GodotProject project, BuildTarget target)
    {
        ExtensionManifest.Clean(project, target);
        NativeBuilder.Clean(project, target);
        Console.WriteLine($"Cleaned {target.Key} {target.Configuration}.");
    }

    private static string GetGodotCppSourceDir(GodotProject project)
    {
        string godotCppSourceDir = project.GodotCppSourceDir;
        if (!File.Exists(Path.Combine(godotCppSourceDir, "CMakeLists.txt")))
        {
            throw new InvalidOperationException($"godot-cpp not found at '{godotCppSourceDir}'. See AZGodotBuildTool --help.");
        }
        string apiFile = $"extension_api-{project.ApiVersion.Replace('.', '-')}.json";
        if (!File.Exists(Path.Combine(godotCppSourceDir, "gdextension", apiFile)))
        {
            throw new InvalidOperationException($"Expected godot-cpp with gdextension/{apiFile} at '{godotCppSourceDir}'.");
        }
        return godotCppSourceDir;
    }
}
