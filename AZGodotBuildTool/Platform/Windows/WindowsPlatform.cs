namespace AZGodotBuildTool;

internal sealed class WindowsPlatform() : BuildPlatform(DesktopPlatform.Windows)
{
    public override bool SupportsVisualStudio => true;
    public override string BinaryExtension => ".dll";
    public override bool UseStaticCrt => true;

    public override void ValidateTarget(BuildTarget target)
    {
        if (target.Architecture != "x86_64")
        {
            throw new InvalidOperationException("The Windows backend currently supports x64.");
        }
    }
}
