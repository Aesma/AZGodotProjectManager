namespace AZGodotBuildTool;

internal static class VisualStudioPlatformAdapter
{
    public static bool SupportsTarget(BuildTarget target) =>
        target.IsNative && BuildPlatform.Get(target.Platform).ProjectGenerator is WindowsProjectGenerator;

    public static string PlatformName(BuildTarget target)
    {
        if (!SupportsTarget(target))
        {
            throw new InvalidOperationException($"Visual Studio requires a native Windows target, got {target.Key}.");
        }
        return BuildPlatform.Get(target.Platform).ProjectGenerator.ArchitectureName(target.Architecture);
    }

    public static (string Toolset, string SdkVersion) Toolset(ToolChainEnvironment environment)
    {
        if (environment is not WindowsToolChainEnvironment windows ||
            string.IsNullOrWhiteSpace(windows.PlatformToolset) || string.IsNullOrWhiteSpace(windows.SdkVersion))
        {
            throw new InvalidOperationException("Missing Visual Studio toolset or Windows SDK version.");
        }
        return (windows.PlatformToolset, windows.SdkVersion);
    }
}
