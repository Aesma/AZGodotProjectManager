namespace AZGodotBuildTool;

internal sealed class LinuxPlatform() : BuildPlatform(DesktopPlatform.Linux)
{
    public override string BinaryExtension => ".so";
    public override string RuntimeSearchPath => "$ORIGIN";
}
