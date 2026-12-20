namespace AZGodotBuildTool;

internal sealed record MacToolChainEnvironment(
    string CompilerId, string CompilerPath, string CompilerVersion, string Generator,
    string? LinkerPath, string? SdkPath, string? DeploymentTarget,
    IReadOnlyDictionary<CppStandardVersion, string> Standards)
    : ToolChainEnvironment(CompilerId, CompilerPath, CompilerVersion, Generator)
{
    public override string StandardOption(CppStandardVersion standard) => Standards[standard];
    protected override CompileUnit CompleteCore(CompileUnit unit) => PosixCompileOptions.Complete(unit);

    protected override IReadOnlyList<string> CreateArguments(CompileUnit unit)
    {
        var extra = new List<string>();
        var options = unit.CompileOptions;
        if (!string.IsNullOrEmpty(SdkPath) && !PosixCompileOptions.HasSysroot(options))
        {
            extra.AddRange(["-isysroot", SdkPath]);
        }
        if (!options.Contains("-arch"))
        {
            extra.AddRange(["-arch", unit.Target.Architecture.Name]);
        }
        if (!string.IsNullOrEmpty(DeploymentTarget) &&
            !options.Any(arg => arg.StartsWith("-mmacosx-version-min=", StringComparison.Ordinal)))
        {
            extra.Add("-mmacosx-version-min=" + DeploymentTarget);
        }
        return PosixCompileOptions.CreateArguments(unit, extra);
    }
}
