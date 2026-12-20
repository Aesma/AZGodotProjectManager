namespace AZGodotBuildTool;

internal sealed class MacProjectGenerator : PlatformProjectGenerator
{
    public override string ArchitectureName(Architecture architecture) => architecture.Name;
    public override string? SdkPath(ToolChainEnvironment environment) => ((MacToolChainEnvironment)environment).SdkPath;
}
