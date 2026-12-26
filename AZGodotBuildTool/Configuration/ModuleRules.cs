namespace AZGodotBuildTool;

public enum ModuleType
{
    Runtime,
    Editor
}

public class ModuleRules
{
    // These declarations must be available before Configure, including on a Game build.
    public virtual ModuleType Type => ModuleType.Runtime;
    // Module-relative or absolute file/directory paths for exclusive resources outside the module.
    public virtual IReadOnlyList<string> EditorOnlyFiles => [];
    public List<string> EditorPlugins { get; } = [];
    public string ProjectDirectory { get; internal set; } = "";
    public string ModuleDirectory { get; internal set; } = "";
    public BuildTarget Target
    {
        get => field ?? throw new InvalidOperationException($"'{ModuleDirectory}': module type must be independent of Target.");
        internal set;
    } = null!;
    // Null inherits the target setting. An explicit Default always requests the project default.
    public CppStandardVersion? CppStandard { get; set; }
    public List<string> PrivateDependencies { get; } = [];
    public List<string> PublicDependencies { get; } = [];
    public List<string> PrivateIncludePaths { get; } = [];
    public List<string> PrivateDefinitions { get; } = [];
    public List<string> PrivateLibraries { get; } = [];
    public List<string> SystemLibraries { get; } = [];
    public List<string> RuntimeDependencies { get; } = [];

    public virtual void Configure() { }
}
