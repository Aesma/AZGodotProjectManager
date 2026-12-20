namespace AZGodotBuildTool;

public readonly partial record struct DesktopPlatform
{
    public static DesktopPlatform Linux { get; } = new("Linux");
}

internal sealed class LinuxPlatformFactory : BuildPlatformFactory
{
    protected override BuildPlatform CreatePlatform() => new LinuxPlatform();
    protected override BuildHostPlatform CreateHost() => new LinuxHostPlatform();
}
