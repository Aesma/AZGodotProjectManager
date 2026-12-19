namespace AZGodotBuildTool;

internal static class NativeBuilder
{
    private static readonly CMakeToolChain CMake = new();
    private static BuildToolChain ToolChain => CMake;

    public static void Generate(GodotProject project, BuildTarget target, IReadOnlySet<ProjectFileFormat> formats)
    {
        bool generateVs = formats.Contains(ProjectFileFormat.VisualStudio);
        bool generateCMake = formats.Contains(ProjectFileFormat.CMake);
        var libraries = ProjectDiscovery.DiscoverLibraries(project);
        if (libraries.Count == 0)
        {
            if (generateVs)
            {
                GenerateIde(project, libraries, null, target, new VisualStudioProjectGenerator());
            }
            if (generateCMake)
            {
                var emptyPlan = NativeBuildPlan.Create(project, libraries, target);
                GenerateCMake(project, emptyPlan, project.GodotCppSourceDir);
            }
            Console.WriteLine("No native modules found.");
            return;
        }

        string godotCppSourceDir = target.IsNative ? GetGodotCppSourceDir(project) : project.GodotCppSourceDir;
        ExtensionManifest.CheckDestinations(libraries);
        if (generateVs)
        {
            GenerateIde(project, libraries, godotCppSourceDir, target, new VisualStudioProjectGenerator());
            if (generateCMake)
            {
                // VS prepares both configurations, including the requested CMake project.
                string source = BuildPaths.CMakeDirectory(project, target);
                Console.WriteLine($"CMake project: {Path.Combine(source, "CMakeLists.txt")}");
            }
            return;
        }

        var plan = CreatePlan(project, libraries, target);
        GenerateCMake(project, plan, godotCppSourceDir);
    }

    public static void Build(GodotProject project, BuildTarget target) =>
        BuildCore(project, target, rebuild: false);

    public static void Rebuild(GodotProject project, BuildTarget target) =>
        BuildCore(project, target, rebuild: true);

    public static void Clean(GodotProject project, BuildTarget target)
    {
        ExtensionManifest.Clean(project, target);
        ToolChain.Clean(project, target);
        Console.WriteLine($"Cleaned {target.Key} {target.Configuration}.");
    }

    private static void BuildCore(GodotProject project, BuildTarget target, bool rebuild)
    {
        var libraries = ProjectDiscovery.DiscoverLibraries(project);
        int prebuilt = PrebuiltAddonValidator.Validate(project, libraries, target);
        if (libraries.Count == 0)
        {
            if (rebuild)
            {
                Clean(project, target);
            }
            Console.WriteLine(prebuilt == 0
                ? "No native modules found."
                : $"Prebuilt extensions ready: {prebuilt} ({target.Feature}).");
            return;
        }

        string godotCppSourceDir = GetGodotCppSourceDir(project);
        ExtensionManifest.CheckDestinations(libraries);
        var plan = CreatePlan(project, libraries, target);
        var conflicts = ExtensionManifest.FindLayoutConflicts(project, libraries, plan.Deployment, target);
        if (rebuild)
        {
            // Keep the installed extensions until the replacement build succeeds.
            ToolChain.Clean(project, target);
        }
        ToolChain.Build(project, plan, godotCppSourceDir);
        ExtensionManifest.Deploy(project, plan, conflicts);
    }

    private static NativeBuildPlan CreatePlan(GodotProject project, List<NativeLibrary> libraries, BuildTarget target)
    {
        var plan = NativeBuildPlan.Create(project, libraries, target);
        RegistrationGenerator.Generate(project, libraries, plan);
        return plan;
    }

    private static void GenerateIde(GodotProject project, List<NativeLibrary> libraries,
        string? godotCppSourceDir, BuildTarget target, ProjectGenerator generator)
    {
        var settings = new Dictionary<string, IdeBuildSettings>();
        if (libraries.Count > 0)
        {
            if (godotCppSourceDir is null)
            {
                throw new InvalidOperationException("Generating IDE settings for native modules requires godot-cpp.");
            }
            foreach (var config in generator.Configurations)
            {
                var variant = target with { Configuration = config };
                var plan = CreatePlan(project, libraries, variant);
                settings.Add(config, ToolChain.PrepareIde(project, plan, godotCppSourceDir));
            }
        }
        generator.Generate(project, libraries, settings.AsReadOnly());
    }

    private static void GenerateCMake(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir)
    {
        var target = plan.Target;
        var source = CMake.GenerateProject(project, plan, godotCppSourceDir);
        Console.WriteLine($"CMake project: {Path.Combine(source, "CMakeLists.txt")}");
        if (plan.Products.Count == 0)
        {
            return;
        }
        if (!target.IsNative)
        {
            Console.WriteLine($"Configure on {target.Key} to produce the compilation database.");
            return;
        }
        var build = CMake.Configure(project, source, target);
        CMake.GenerateBindings(project, target, build);
        if (target.Platform != DesktopPlatform.Windows)
        {
            Console.WriteLine($"Compilation database: {Path.Combine(build, "compile_commands.json")}");
        }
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
