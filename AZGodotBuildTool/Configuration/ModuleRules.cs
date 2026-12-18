namespace AZGodotBuildTool;

public class ModuleRules
{
    public string ProjectDirectory { get; internal set; } = "";
    public string ModuleDirectory { get; internal set; } = "";
    public BuildTarget Target { get; internal set; } = null!;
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
