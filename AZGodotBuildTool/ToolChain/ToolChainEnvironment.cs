namespace AZGodotBuildTool;

// Selected tools, distinct from the requested TargetRules.
internal abstract record ToolChainEnvironment(ToolChainEnvironment.Settings Tools)
{
    // Keep the selected environment independent of the backend's cache and raw target documents.
    internal sealed record Settings(string CompilerId, string CompilerPath, string CompilerVersion,
        string CompilerFrontend, string? SimulateId, string? CompilerTarget, string TargetSystem,
        Architecture TargetArchitecture, string Generator, string GeneratorPlatform, bool MultiConfig,
        string? LinkerPath, IReadOnlyList<string> ImplicitIncludeDirectories,
        IReadOnlyList<string> ImplicitLibraryDirectories, IReadOnlyList<string> ImplicitLibraries,
        IReadOnlyDictionary<CppStandardVersion, string> Standards);

    public string CompilerId => Tools.CompilerId;
    public string CompilerPath => Tools.CompilerPath;
    public string CompilerVersion => Tools.CompilerVersion;
    public string CompilerFrontend => Tools.CompilerFrontend;
    public string? SimulateId => Tools.SimulateId;
    public string? CompilerTarget => Tools.CompilerTarget;
    public string TargetSystem => Tools.TargetSystem;
    public Architecture TargetArchitecture => Tools.TargetArchitecture;
    public string Generator => Tools.Generator;
    public string GeneratorPlatform => Tools.GeneratorPlatform;
    public bool MultiConfig => Tools.MultiConfig;
    public string? LinkerPath => Tools.LinkerPath;
    public IReadOnlyList<string> ImplicitIncludeDirectories => Tools.ImplicitIncludeDirectories;
    public IReadOnlyList<string> ImplicitLibraryDirectories => Tools.ImplicitLibraryDirectories;
    public IReadOnlyList<string> ImplicitLibraries => Tools.ImplicitLibraries;

    public virtual string StandardOption(CppStandardVersion standard) =>
        Tools.Standards[standard];

    public IReadOnlyList<string> HeaderOptions(CompileUnit project, CppStandardVersion standard)
    {
        if (standard == project.CppStandard)
        {
            return project.CompileOptions;
        }
        var current = StandardOption(project.CppStandard);
        var requested = StandardOption(standard);
        var options = project.CompileOptions.Where(option => option != current).ToList();
        if (requested.Length != 0)
        {
            options.Add(requested);
        }
        return options;
    }

    public CompileUnit Complete(CompileUnit unit)
    {
        var completed = CompleteCore(unit);
        return completed with { Arguments = CreateArguments(completed) };
    }

    public abstract CompileUnit CompleteArguments(CompileUnit unit, IReadOnlyList<string> arguments);
    protected abstract CompileUnit CompleteCore(CompileUnit unit);
    protected abstract IReadOnlyList<string> CreateArguments(CompileUnit unit);
}
