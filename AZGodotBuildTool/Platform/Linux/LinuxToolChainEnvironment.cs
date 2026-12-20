namespace AZGodotBuildTool;

internal sealed record LinuxToolChainEnvironment(
    string CompilerId, string CompilerPath, string CompilerVersion, string Generator,
    string? LinkerPath, string? Sysroot, IReadOnlyDictionary<CppStandardVersion, string> Standards)
    : ToolChainEnvironment(CompilerId, CompilerPath, CompilerVersion, Generator)
{
    public override string StandardOption(CppStandardVersion standard) => Standards[standard];
    public override CompileUnit Complete(CompileUnit unit) => PosixCompileOptions.Complete(unit);
}
