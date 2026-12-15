namespace AZGodotBuildTool;

internal sealed class MacPlatform() : BuildPlatform(DesktopPlatform.MacOS)
{
    protected override string DefaultCrossArchitecture => "arm64";
    public override string BinaryExtension => ".dylib";
    public override string RuntimeSearchPath => "@loader_path;@executable_path/../Frameworks";
}
