namespace AZGodotBuildTool;

internal abstract class BuildToolChain
{
    public abstract void Build(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir);
    public abstract void Clean(GodotProject project, BuildTarget target);

    // Return the build directory containing the index for this configuration.
    public abstract string PrepareIde(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir);
}
