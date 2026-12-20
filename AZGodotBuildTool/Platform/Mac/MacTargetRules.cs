namespace AZGodotBuildTool;

internal sealed class MacTargetRules(BuildTarget target) : TargetRules(target)
{
    public string? SdkPath { get; init; }
    public string? DeploymentTarget { get; init; }
}
