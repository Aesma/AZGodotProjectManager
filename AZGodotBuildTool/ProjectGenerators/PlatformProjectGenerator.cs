namespace AZGodotBuildTool;

internal abstract class PlatformProjectGenerator
{
    public abstract string ArchitectureName(Architecture architecture);
    public virtual string? SdkPath(ToolChainEnvironment environment) => null;
}
