namespace AZGodotBuildTool;

public readonly partial record struct DesktopPlatform
{
    public static DesktopPlatform Windows { get; } = new("Windows");
}

internal sealed class WindowsPlatformFactory : BuildPlatformFactory
{
    protected override BuildPlatform CreatePlatform() => new WindowsPlatform();
    protected override BuildHostPlatform CreateHost() => new WindowsHostPlatform();
}
