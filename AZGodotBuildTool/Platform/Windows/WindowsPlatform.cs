namespace AZGodotBuildTool;

internal sealed class WindowsPlatform() : BuildPlatform(DesktopPlatform.Windows, Architecture.X64)
{
    public override string BinaryExtension => ".dll";
    public override PlatformPath Paths { get; } = new(path =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '/' or '\\' ||
        path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal), "Win64");
    public override GodotPlatform Godot { get; } = new WindowsGodotPlatform();
    public override PlatformProjectGenerator ProjectGenerator { get; } = new WindowsProjectGenerator();

    public override TargetRules CreateTargetRules(BuildTarget target) => new WindowsTargetRules(target);
    public override BuildToolChain CreateToolChain(BuildTarget target) => new WindowsToolChain(target);

    public override void SetUpEnvironment(TargetRules rules, CppCompileEnvironment compile, LinkEnvironment link)
    {
        compile.UseStaticCrt = ((WindowsTargetRules)rules).UseStaticCrt;
    }
}
