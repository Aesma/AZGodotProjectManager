namespace AZGodotBuildTool;

internal abstract class BuildPlatform(DesktopPlatform platform)
{
    private static readonly BuildPlatform Windows = new WindowsPlatform();
    private static readonly BuildPlatform Linux = new LinuxPlatform();
    private static readonly BuildPlatform Mac = new MacPlatform();

    public static BuildPlatform Get(DesktopPlatform platform) => platform switch
    {
        DesktopPlatform.Windows => Windows,
        DesktopPlatform.Linux => Linux,
        // Preserve the .dylib fallback for numeric platform tags read from existing manifests.
        _ => Mac
    };

    private bool IsHostPlatform => platform == BuildHostPlatform.Current.Platform;
    protected virtual string DefaultCrossArchitecture => "x86_64";
    public string DefaultArchitecture => IsHostPlatform
        ? BuildHostPlatform.Current.Architecture : DefaultCrossArchitecture;
    public virtual bool SupportsVisualStudio => false;
    public abstract string BinaryExtension { get; }
    public virtual bool UseStaticCrt => false;
    public virtual string? RuntimeSearchPath => null;

    public virtual void ValidateTarget(BuildTarget target) { }

    public virtual void SetUpEnvironment(TargetRules targetRules, CppCompileEnvironment compile, LinkEnvironment link)
    {
        compile.UseStaticCrt = UseStaticCrt;
        link.RuntimeSearchPath = RuntimeSearchPath;
    }
}
