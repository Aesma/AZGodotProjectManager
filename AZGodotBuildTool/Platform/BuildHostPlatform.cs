using System.Runtime.InteropServices;

namespace AZGodotBuildTool;

internal sealed class BuildHostPlatform
{
    public static BuildHostPlatform Current { get; } = new();

    private BuildHostPlatform() { }

    public DesktopPlatform Platform => OperatingSystem.IsWindows() ? DesktopPlatform.Windows
        : OperatingSystem.IsLinux() ? DesktopPlatform.Linux
        : OperatingSystem.IsMacOS() ? DesktopPlatform.MacOS
        : throw new InvalidOperationException("AZGodotBuildTool supports Windows, Linux and macOS.");
    public string Architecture => RuntimeInformation.ProcessArchitecture switch
    {
        System.Runtime.InteropServices.Architecture.X64 => "x86_64",
        System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
        var other => throw new InvalidOperationException($"Unsupported architecture: {other}")
    };

    public ProjectFileFormat DefaultProjectFileFormat => Platform == DesktopPlatform.Windows
        ? ProjectFileFormat.VisualStudio : ProjectFileFormat.CMake;
}
