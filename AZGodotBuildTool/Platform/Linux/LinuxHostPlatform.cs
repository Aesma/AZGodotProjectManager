namespace AZGodotBuildTool;

internal sealed class LinuxHostPlatform() : BuildHostPlatform(DesktopPlatform.Linux)
{
    internal override bool IsCurrent => OperatingSystem.IsLinux();
    public override ProjectFileFormat DefaultProjectFileFormat => new(CMakeToolChain.FormatName);
}
