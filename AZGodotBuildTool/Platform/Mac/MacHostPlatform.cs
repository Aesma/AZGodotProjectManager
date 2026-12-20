namespace AZGodotBuildTool;

internal sealed class MacHostPlatform() : BuildHostPlatform(DesktopPlatform.MacOS)
{
    internal override bool IsCurrent => OperatingSystem.IsMacOS();
    public override ProjectFileFormat DefaultProjectFileFormat => new(CMakeToolChain.FormatName);
}
