using System.Runtime.InteropServices;

namespace AZGodotBuildTool;

public enum DesktopPlatform
{
    Windows,
    Linux,
    MacOS
}

public sealed record BuildTarget(DesktopPlatform Platform, string Architecture, string Configuration)
{
    internal static DesktopPlatform HostPlatform => OperatingSystem.IsWindows() ? DesktopPlatform.Windows
        : OperatingSystem.IsLinux() ? DesktopPlatform.Linux
        : OperatingSystem.IsMacOS() ? DesktopPlatform.MacOS
        : throw new InvalidOperationException("AZGodotBuildTool supports Windows, Linux and macOS.");
    internal static string HostArch => RuntimeInformation.ProcessArchitecture switch
    {
        System.Runtime.InteropServices.Architecture.X64 => "x86_64",
        System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
        var other => throw new InvalidOperationException($"Unsupported architecture: {other}")
    };
    internal bool IsNative => Platform == HostPlatform && Architecture == HostArch;
    internal string PlatformName => Platform.ToString().ToLowerInvariant();
    internal string Key => $"{PlatformName}-{Architecture}";
    internal string Feature => $"{PlatformName}.{Configuration.ToLowerInvariant()}.{Architecture}";
    internal string Extension => Platform switch
    {
        DesktopPlatform.Windows => ".dll",
        DesktopPlatform.Linux => ".so",
        _ => ".dylib"
    };
    internal string Suffix => "." + Feature + Extension;
    // Keep the existing Win64 tree so clean/rebuild also work with earlier projects.
    internal string ConfigPath(string parent) => Platform == DesktopPlatform.Windows && Architecture == "x86_64"
        ? Path.Combine(parent, Configuration) : Path.Combine(parent, Key, Configuration);
}
