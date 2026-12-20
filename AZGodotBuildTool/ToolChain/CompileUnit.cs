namespace AZGodotBuildTool;

// A source may be compiled once for each consuming product. An entry point belongs to the product.
internal sealed record CompileUnit(
    BuildTarget Target,
    NativeProduct Product,
    NativeModule? Module,
    string SourceFile,
    string WorkingDirectory,
    IReadOnlyList<string> IncludeDirectories,
    IReadOnlyList<string> SystemIncludeDirectories,
    IReadOnlyList<string> Definitions,
    CppStandardVersion CppStandard,
    IReadOnlyList<string> CompileOptions,
    ToolChainEnvironment Environment)
{
    public required string BackendTarget { get; init; }
    public required string BackendProjectDirectory { get; init; }
    public string? Sysroot { get; init; }
    public string? LanguageStandard { get; init; }
    public IReadOnlyList<string> CommandFragments { get; init; } = [];

    // Compiler executable followed by individual arguments, without shell escaping.
    public IReadOnlyList<string> Arguments { get; init; } = [];
}
