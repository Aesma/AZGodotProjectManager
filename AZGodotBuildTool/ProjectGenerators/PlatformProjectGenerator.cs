namespace AZGodotBuildTool;

internal abstract class PlatformProjectGenerator
{
    public virtual bool SupportsVisualStudio => false;
    public abstract string ArchitectureName(Architecture architecture);
    public virtual string? SdkPath(ToolChainEnvironment environment) => null;
}
