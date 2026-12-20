namespace AZGodotBuildTool;

internal sealed record MacToolChainEnvironment(
    string CompilerId, string CompilerPath, string CompilerVersion, string Generator,
    string? LinkerPath, string? SdkPath, string? DeploymentTarget,
    IReadOnlyDictionary<CppStandardVersion, string> Standards)
    : ToolChainEnvironment(CompilerId, CompilerPath, CompilerVersion, Generator)
{
    public override string StandardOption(CppStandardVersion standard) => Standards[standard];
    public override CompileUnit Complete(CompileUnit unit) => PosixCompileOptions.Complete(unit);
}
