namespace AZGodotBuildTool;

public enum DesktopPlatform
{
    Windows,
    Linux,
    MacOS
}

public sealed record BuildTarget(DesktopPlatform Platform, string Architecture, string Configuration)
{
    internal bool IsNative => Platform == BuildHostPlatform.Current.Platform &&
        Architecture == BuildHostPlatform.Current.Architecture;
    internal string PlatformName => Platform.ToString().ToLowerInvariant();
    internal string Key => $"{PlatformName}-{Architecture}";
    internal string Feature => $"{PlatformName}.{Configuration.ToLowerInvariant()}.{Architecture}";
    internal string Extension => BuildPlatform.Get(Platform).BinaryExtension;
    internal string Suffix => "." + Feature + Extension;
    internal string ConfigPath(string parent) => BuildPaths.ConfigPath(parent, this);
}
