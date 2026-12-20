namespace AZGodotBuildTool;

internal sealed class MacPlatform() : BuildPlatform(DesktopPlatform.MacOS, Architecture.Arm64, Architecture.X64)
{
    public override IReadOnlyList<string> ToolChainVariables =>
        ["SDKROOT", "MACOSX_DEPLOYMENT_TARGET", "DEVELOPER_DIR", "CMAKE_OSX_ARCHITECTURES"];
    public override string BinaryExtension => ".dylib";
    public override PlatformPath Paths { get; } = new(path => path.StartsWith('/'));
    public override GodotPlatform Godot { get; } = new MacGodotPlatform();
    public override PlatformProjectGenerator ProjectGenerator { get; } = new MacProjectGenerator();

    public override TargetRules CreateTargetRules(BuildTarget target) => new MacTargetRules(target);
    public override BuildToolChain CreateToolChain(BuildTarget target) => new MacToolChain(target);

    public override void SetUpEnvironment(TargetRules rules, CppCompileEnvironment compile, LinkEnvironment link)
    {
        link.RuntimeSearchPaths.AddRange(["@loader_path", "@executable_path/../Frameworks"]);
    }
}
