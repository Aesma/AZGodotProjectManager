namespace AZGodotBuildTool;

internal sealed class LinuxProjectGenerator : PlatformProjectGenerator
{
    public override string ArchitectureName(Architecture architecture) => architecture == Architecture.Arm64 ? "aarch64" : architecture.Name;
    public override string? SdkPath(ToolChainEnvironment environment) => ((LinuxToolChainEnvironment)environment).Sysroot;
}
