namespace AZGodotBuildTool;

internal abstract class BuildToolChain(BuildTarget target)
{
    public BuildTarget Target { get; } = target;
    public abstract string BackendName { get; }
    public abstract IReadOnlyList<string> BackendAliases { get; }

    // An empty project or a foreign export has a project file but no configured build.
    internal sealed record Preparation(string ProjectFile, string? BuildDirectory = null,
        CompilationModel? Compilation = null, string? CompilationDatabase = null);

    public abstract Preparation Prepare(GodotProject project, NativeBuildPlan plan, GodotCppSDK sdk,
        bool generateBindings);
    public abstract void Build(GodotProject project, Preparation prepared);
    public abstract void Clean(GodotProject project);
}
