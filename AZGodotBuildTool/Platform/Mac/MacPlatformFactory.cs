namespace AZGodotBuildTool;

public readonly partial record struct DesktopPlatform
{
    public static DesktopPlatform MacOS { get; } = new("MacOS");
}

internal sealed class MacPlatformFactory : BuildPlatformFactory
{
    protected override BuildPlatform CreatePlatform() => new MacPlatform();
    protected override BuildHostPlatform CreateHost() => new MacHostPlatform();
}
