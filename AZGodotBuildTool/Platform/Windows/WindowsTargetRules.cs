namespace AZGodotBuildTool;

internal sealed class WindowsTargetRules(BuildTarget target) : TargetRules(target)
{
    public string Compiler { get; init; } = "MSVC";
    public string? Toolset { get; init; }
    public string? SdkVersion { get; init; }
    public bool UseStaticCrt { get; init; } = true;
}
