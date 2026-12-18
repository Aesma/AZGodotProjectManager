namespace AZGodotBuildTool;

internal static class NativeBuilder
{
    private static readonly CMakeToolChain CMake = new();
    private static BuildToolChain ToolChain => CMake;

    public static void Build(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir) =>
        ToolChain.Build(project, plan, godotCppSourceDir);

    public static void Clean(GodotProject project, BuildTarget target) =>
        ToolChain.Clean(project, target);

    public static void GenerateIde(GodotProject project, List<NativeLibrary> libraries,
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
                var plan = NativeBuildPlan.Create(project, libraries, variant);
                RegistrationGenerator.Generate(project, libraries, plan);
                settings.Add(config, ToolChain.PrepareIde(project, plan, godotCppSourceDir));
            }
        }
        generator.Generate(project, libraries, settings.AsReadOnly());
    }

    public static void GenerateCMake(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir)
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
}
