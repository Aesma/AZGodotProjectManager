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

    public override string PrepareIde(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir)
    {
        var build = GenerateAndConfigure(project, plan, godotCppSourceDir);
        GenerateBindings(project, plan.Target, build);
        return build;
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
