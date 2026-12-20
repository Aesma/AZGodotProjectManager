namespace AZGodotBuildTool;

internal sealed class WindowsHostPlatform() : BuildHostPlatform(DesktopPlatform.Windows)
{
    internal override bool IsCurrent => OperatingSystem.IsWindows();
    public override ProjectFileFormat DefaultProjectFileFormat => ProjectFileFormat.VisualStudio;
    public override string ExecutableSuffix => ".exe";
    public override StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;
}
