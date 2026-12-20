namespace AZGodotBuildTool;

public readonly partial record struct DesktopPlatform
{
    public static string WindowsBinaryDirectory(Architecture architecture) =>
        architecture == Architecture.X64 ? "Win64" :
        architecture == Architecture.Arm64 ? "WinArm64" :
        architecture == Architecture.X86 ? "Win32" :
        architecture == Architecture.Arm32 ? "WinArm32" :
        throw new InvalidOperationException($"Unknown Windows binary directory for '{architecture}'.");
}

internal sealed class WindowsPlatform() : BuildPlatform(DesktopPlatform.Windows, Architecture.X64,
    Architecture.Arm64, Architecture.X86, Architecture.Arm32)
{
    public override IReadOnlyList<string> ToolChainVariables => ["VCToolsVersion", "WindowsSDKVersion", "VSCMD_ARG_TGT_ARCH"];
    public override string BinaryExtension => ".dll";
    public override PlatformPath Paths { get; } = new(path =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '/' or '\\' ||
        path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal),
        binaryDirectory: target => DesktopPlatform.WindowsBinaryDirectory(target.Architecture));
    public override GodotPlatform Godot { get; } = new WindowsGodotPlatform();
    public override PlatformProjectGenerator ProjectGenerator { get; } = new WindowsProjectGenerator();

    public override TargetRules CreateTargetRules(BuildTarget target) => new WindowsTargetRules(target);
    public override BuildToolChain CreateToolChain(BuildTarget target) => new WindowsToolChain(target);

    public override void SetUpEnvironment(TargetRules rules, CppCompileEnvironment compile, LinkEnvironment link) { }
}
