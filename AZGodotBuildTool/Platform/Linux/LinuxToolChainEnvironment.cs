namespace AZGodotBuildTool;

internal sealed record LinuxToolChainEnvironment(ToolChainEnvironment.Settings Tools, string? CompileSysroot, string? LinkSysroot)
    : ToolChainEnvironment(Tools)
{
    public override CompileUnit CompleteArguments(CompileUnit unit, IReadOnlyList<string> arguments) =>
        PosixCompileOptions.CompleteArguments(unit, arguments);

    protected override CompileUnit CompleteCore(CompileUnit unit) => PosixCompileOptions.Complete(unit);

    protected override IReadOnlyList<string> CreateArguments(CompileUnit unit)
    {
        var extra = new List<string>();
        string? sysroot = unit.Sysroot ?? CompileSysroot;
        if (!string.IsNullOrEmpty(sysroot) && !PosixCompileOptions.HasSysroot(unit.CompileOptions))
        {
            extra.Add("--sysroot=" + sysroot);
        }
        return PosixCompileOptions.CreateArguments(unit, extra);
    }
}
