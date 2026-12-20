namespace AZGodotBuildTool;

// Selected tools, distinct from the requested TargetRules.
internal abstract record ToolChainEnvironment(
    string CompilerId, string CompilerPath, string CompilerVersion, string Generator)
{
    public abstract string StandardOption(CppStandardVersion standard);
    public abstract CompileUnit Complete(CompileUnit unit);
}
