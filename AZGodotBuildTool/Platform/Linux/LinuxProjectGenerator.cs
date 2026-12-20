namespace AZGodotBuildTool;

internal sealed class LinuxProjectGenerator : PlatformProjectGenerator
{
    public override string ArchitectureName(Architecture architecture)
    {
        if (architecture == Architecture.Arm64) return "aarch64";
        if (architecture == Architecture.Arm32) return "arm";
        if (architecture == Architecture.X86) return "i686";
        return architecture.Name;
    }

    public override string? SdkPath(ToolChainEnvironment environment) =>
        ((LinuxToolChainEnvironment)environment).CompileSysroot;
}
