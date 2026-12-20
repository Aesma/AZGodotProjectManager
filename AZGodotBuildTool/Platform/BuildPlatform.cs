namespace AZGodotBuildTool;

internal abstract class BuildPlatform(DesktopPlatform platform, Architecture crossDefault, params Architecture[] others)
{
    public static BuildPlatform Get(DesktopPlatform platform) =>
        BuildPlatformFactory.Platforms.TryGetValue(platform.Name, out var registered)
            ? registered
            : throw new InvalidOperationException($"Unregistered platform '{platform}'.");

    public DesktopPlatform Platform { get; } = platform;
    public IReadOnlyList<Architecture> Architectures { get; } = [crossDefault, .. others];
    public Architecture DefaultArchitecture => Platform == BuildHostPlatform.Current.Platform
        ? BuildHostPlatform.Current.Architecture : crossDefault;
    public virtual IReadOnlyList<string> ToolChainVariables => [];
    public abstract string BinaryExtension { get; }
    public abstract PlatformPath Paths { get; }
    public abstract GodotPlatform Godot { get; }
    public abstract PlatformProjectGenerator ProjectGenerator { get; }

    public virtual void ValidateTarget(BuildTarget target)
    {
        if (target.Platform != Platform || !Architectures.Contains(target.Architecture))
        {
            throw new InvalidOperationException($"Unsupported target '{target.Key}'. {Platform} supports {string.Join(", ", Architectures)}.");
        }
    }

    public abstract TargetRules CreateTargetRules(BuildTarget target);
    public abstract void SetUpEnvironment(TargetRules rules, CppCompileEnvironment compile, LinkEnvironment link);
    public abstract BuildToolChain CreateToolChain(BuildTarget target);
}
