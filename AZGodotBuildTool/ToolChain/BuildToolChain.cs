namespace AZGodotBuildTool;

internal abstract class BuildToolChain
{
    public abstract void Build(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir);
    public abstract void Clean(GodotProject project, BuildTarget target);

    // Prepare and read all project and module settings for this configuration.
    public abstract IdeBuildSettings PrepareIde(GodotProject project, NativeBuildPlan plan, string godotCppSourceDir);
}
