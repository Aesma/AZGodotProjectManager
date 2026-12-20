namespace AZGodotBuildTool;

internal sealed class LinuxTargetRules(BuildTarget target) : TargetRules(target)
{
    public string? CompilerPath { get; init; }
    public string? Sysroot { get; init; }
}
