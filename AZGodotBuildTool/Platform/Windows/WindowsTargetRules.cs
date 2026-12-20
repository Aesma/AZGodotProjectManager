namespace AZGodotBuildTool;

internal sealed class WindowsTargetRules(BuildTarget target) : TargetRules(target)
{
    public string? SdkVersion { get; init; }
    public bool? UseStaticCrt { get; init; }
}
