using System.Runtime.InteropServices;

namespace AZGodotBuildTool;

internal abstract class BuildHostPlatform(DesktopPlatform platform)
{
    public static BuildHostPlatform Current => BuildPlatformFactory.Host;

    public DesktopPlatform Platform { get; } = platform;
    internal abstract bool IsCurrent { get; }
    public abstract ProjectFileFormat DefaultProjectFileFormat { get; }
    public virtual IReadOnlyList<string> ParseArguments(string command) => PosixCompileOptions.Parse(command);
    public virtual string ExecutableSuffix => "";
    public virtual StringComparer PathComparer => StringComparer.Ordinal;

    // The process can run under emulation, so OSArchitecture alone is insufficient.
    public Architecture Architecture =>
        Architecture.TryParse(RuntimeInformation.ProcessArchitecture.ToString(), out var architecture)
            ? architecture
            : throw new InvalidOperationException($"Unsupported process architecture: {RuntimeInformation.ProcessArchitecture}.");
}
