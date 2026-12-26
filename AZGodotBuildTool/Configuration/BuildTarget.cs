namespace AZGodotBuildTool;

public enum TargetType
{
    Game,
    Editor
}

public sealed record BuildTarget(DesktopPlatform Platform, Architecture Architecture, string Configuration)
{
    public TargetType Type { get; init; } = TargetType.Game;
    internal static IReadOnlyList<string> Configurations { get; } = ["Debug", "Release"];
    internal ToolChainRequest Request { get; init; } = new();
    internal bool ExportOnly { get; init; }
    internal bool IsNative => Platform == BuildHostPlatform.Current.Platform &&
        Architecture == BuildHostPlatform.Current.Architecture;
    internal string PlatformName => Platform.Name.ToLowerInvariant();
    internal string Key => $"{PlatformName}-{Architecture}";
    // Both editor configurations run under the same Godot feature. Only one can be active.
    internal string Feature => $"{PlatformName}.{(Type == TargetType.Editor ? "editor" : Configuration.ToLowerInvariant())}.{Architecture}";
    internal string Extension => BuildPlatform.Get(Platform).BinaryExtension;
    internal string Suffix => Type == TargetType.Editor
        ? $".{PlatformName}.editor.{Configuration.ToLowerInvariant()}.{Architecture}{Extension}"
        : "." + Feature + Extension;
    internal string ConfigPath(string parent) => BuildPaths.ConfigPath(parent, this);
}
