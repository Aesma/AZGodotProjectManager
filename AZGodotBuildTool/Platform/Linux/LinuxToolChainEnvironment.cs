namespace AZGodotBuildTool;

internal sealed record LinuxToolChainEnvironment(
    string CompilerId, string CompilerPath, string CompilerVersion, string Generator,
    string? LinkerPath, string? Sysroot, IReadOnlyDictionary<CppStandardVersion, string> Standards)
    : ToolChainEnvironment(CompilerId, CompilerPath, CompilerVersion, Generator)
{
    public override string StandardOption(CppStandardVersion standard) => Standards[standard];
    protected override CompileUnit CompleteCore(CompileUnit unit) => PosixCompileOptions.Complete(unit);

    protected override IReadOnlyList<string> CreateArguments(CompileUnit unit)
    {
        var extra = new List<string>();
        if (!string.IsNullOrEmpty(Sysroot) && !PosixCompileOptions.HasSysroot(unit.CompileOptions))
        {
            extra.Add("--sysroot=" + Sysroot);
        }
        return PosixCompileOptions.CreateArguments(unit, extra);
    }
}
