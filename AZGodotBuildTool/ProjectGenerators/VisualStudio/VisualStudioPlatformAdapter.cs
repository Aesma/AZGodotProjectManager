namespace AZGodotBuildTool;

internal static class VisualStudioPlatformAdapter
{
    public static bool SupportsTarget(BuildTarget target) =>
        !target.ExportOnly && BuildPlatform.Get(target.Platform).ProjectGenerator.SupportsVisualStudio;

    public static (string Platform, int? MajorVersion) SolutionSettings(BuildTarget target,
        IEnumerable<IdeBuildSettings> settings)
    {
        string? platform = null;
        int? major = null;
        foreach (var model in settings)
        {
            var environment = model.Environment;
            // Non-MSBuild backends and empty projects may have no VS-specific metadata.
            if (environment is not WindowsToolChainEnvironment windows)
            {
                continue;
            }
            var selected = environment.GeneratorPlatform.Split(',')[0];
            if (!string.IsNullOrWhiteSpace(selected))
            {
                if (platform != null && platform != selected)
                {
                    throw new InvalidOperationException($"Conflicting solution platforms '{platform}' and '{selected}'.");
                }
                platform = selected;
            }
            if (int.TryParse(windows.VisualStudioVersion?.Split('.')[0], out int version))
            {
                if (major != null && major != version)
                {
                    throw new InvalidOperationException($"Conflicting Visual Studio versions {major} and {version}.");
                }
                major = version;
            }
        }
        platform ??= BuildPlatform.Get(target.Platform).ProjectGenerator.ArchitectureName(target.Architecture);
        return (platform, major);
    }

    public static (string? Toolset, string? SdkVersion) Toolset(ToolChainEnvironment environment) =>
        environment is WindowsToolChainEnvironment windows ? (windows.PlatformToolset, windows.SdkVersion) : (null, null);
}
