namespace AZGodotBuildTool;

internal sealed record MacToolChainEnvironment(ToolChainEnvironment.Settings Tools, string? SdkPath,
    string? DeploymentTarget, IReadOnlyList<string> Architectures) : ToolChainEnvironment(Tools)
{
    public override CompileUnit CompleteArguments(CompileUnit unit, IReadOnlyList<string> arguments) =>
        PosixCompileOptions.CompleteArguments(unit, arguments);

    protected override CompileUnit CompleteCore(CompileUnit unit) => PosixCompileOptions.Complete(unit);

    protected override IReadOnlyList<string> CreateArguments(CompileUnit unit)
    {
        var extra = new List<string>();
        var options = unit.CompileOptions;
        string? sdk = unit.Sysroot ?? SdkPath;
        if (!string.IsNullOrEmpty(sdk) && !PosixCompileOptions.HasSysroot(options))
        {
            extra.AddRange(["-isysroot", sdk]);
        }
        if (!options.Contains("-arch"))
        {
            foreach (string architecture in Architectures)
            {
                extra.AddRange(["-arch", architecture]);
            }
        }
        if (!string.IsNullOrEmpty(DeploymentTarget) &&
            !options.Any(arg => arg.StartsWith("-mmacosx-version-min=", StringComparison.Ordinal)))
        {
            extra.Add("-mmacosx-version-min=" + DeploymentTarget);
        }
        return PosixCompileOptions.CreateArguments(unit, extra);
    }
}
