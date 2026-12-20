namespace AZGodotBuildTool;

internal sealed class LinuxPlatform() : BuildPlatform(DesktopPlatform.Linux,
    Architecture.X64, Architecture.Arm64, Architecture.X86, Architecture.Arm32)
{
    public override string BinaryExtension => ".so";
    public override PlatformPath Paths { get; } = new(path => path.StartsWith('/'));
    public override GodotPlatform Godot { get; } = new LinuxGodotPlatform();
    public override PlatformProjectGenerator ProjectGenerator { get; } = new LinuxProjectGenerator();

    public override TargetRules CreateTargetRules(BuildTarget target) => new LinuxTargetRules(target);
    public override BuildToolChain CreateToolChain(BuildTarget target) => new LinuxToolChain(target);

    public override void SetUpEnvironment(TargetRules rules, CppCompileEnvironment compile, LinkEnvironment link)
    {
        link.RuntimeSearchPaths.Add("$ORIGIN");
    }
}
