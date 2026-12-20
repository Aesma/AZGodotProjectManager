namespace AZGodotBuildTool;

internal abstract class BuildToolChain(BuildTarget target)
{
    public BuildTarget Target { get; } = target;
    public abstract string BackendName { get; }
    public abstract IReadOnlyList<string> BackendAliases { get; }

    // An empty project or a foreign export has a project file but no configured build.
    internal sealed record Preparation(string ProjectFile, string? BuildDirectory = null,
        CompilationModel? Compilation = null, string? CompilationDatabase = null,
        IReadOnlyDictionary<NativeProduct, string>? Artifacts = null, bool MultiConfig = false,
        GodotCppSDK.BuildSettings? SdkSettings = null);

    public abstract BuildTarget ResolveTarget(GodotProject project, bool backendOnly, bool probe);
    public abstract BuildTarget ResolveCleanTarget(GodotProject project);

    public abstract Preparation Prepare(GodotProject project, NativeBuildPlan plan, GodotCppSDK sdk,
        bool generateBindings, bool requireModel = false);
    public abstract void Build(GodotProject project, Preparation prepared);
    // Returns whether the selected backend owns the project's shared deployment.
    public abstract bool Clean(GodotProject project);
}
