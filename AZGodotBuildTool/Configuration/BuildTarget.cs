namespace AZGodotBuildTool;

public sealed record BuildTarget(DesktopPlatform Platform, Architecture Architecture, string Configuration)
{
    internal static IReadOnlyList<string> Configurations { get; } = ["Debug", "Release"];
    internal ToolChainRequest Request { get; init; } = new();
    internal bool ExportOnly { get; init; }
    internal bool IsNative => Platform == BuildHostPlatform.Current.Platform &&
        Architecture == BuildHostPlatform.Current.Architecture;
    internal string PlatformName => Platform.Name.ToLowerInvariant();
    internal string Key => $"{PlatformName}-{Architecture}";
    internal string Feature => $"{PlatformName}.{Configuration.ToLowerInvariant()}.{Architecture}";
    internal string Extension => BuildPlatform.Get(Platform).BinaryExtension;
    internal string Suffix => "." + Feature + Extension;
    internal string ConfigPath(string parent) => BuildPaths.ConfigPath(parent, this);
}
