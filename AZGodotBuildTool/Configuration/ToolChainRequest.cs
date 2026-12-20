namespace AZGodotBuildTool;

// Only user selections belong here. Discovered defaults are scoped to the configured toolchain.
internal sealed record ToolChainRequest
{
    public string? Compiler { get; init; }
    public string? Generator { get; init; }
    public string? Toolset { get; init; }
    public string? ToolchainFile { get; init; }
    public bool ExplicitArchitecture { get; init; }
    public ToolChainRequest ResolvePaths(GodotProject project)
    {
        string? compiler = Compiler != null && Path.GetFileName(Compiler) != Compiler
            ? Path.GetFullPath(Compiler, project.Root) : Compiler;
        string? file = ToolchainFile == null ? null : Path.GetFullPath(ToolchainFile, project.Root);
        return this with { Compiler = compiler, ToolchainFile = file };
    }

    public bool HasSelection => Compiler != null || Generator != null || Toolset != null || ToolchainFile != null;
}
