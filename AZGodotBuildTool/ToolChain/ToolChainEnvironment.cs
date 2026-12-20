namespace AZGodotBuildTool;

// Selected tools, distinct from the requested TargetRules.
internal abstract record ToolChainEnvironment(
    string CompilerId, string CompilerPath, string CompilerVersion, string Generator)
{
    public abstract string StandardOption(CppStandardVersion standard);
    public CompileUnit Complete(CompileUnit unit)
    {
        var completed = CompleteCore(unit);
        return completed with { Arguments = CreateArguments(completed) };
    }

    protected abstract CompileUnit CompleteCore(CompileUnit unit);
    protected abstract IReadOnlyList<string> CreateArguments(CompileUnit unit);
}
