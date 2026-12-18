namespace AZGodotBuildTool;

internal static class NativeBuilder
{
    private static readonly CMakeToolChain CMake = new();
    private static BuildToolChain ToolChain => CMake;

    public static void Build(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir) =>
        ToolChain.Build(project, plan, godotCppSourceDir);

    public static void Clean(GodotProject project, BuildTarget target) =>
        ToolChain.Clean(project, target);

    public static string PrepareIde(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir) =>
        ToolChain.PrepareIde(project, plan, godotCppSourceDir);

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
