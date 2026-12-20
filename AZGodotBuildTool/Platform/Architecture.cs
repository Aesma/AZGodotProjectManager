using ProcessArch = System.Runtime.InteropServices.Architecture;

namespace AZGodotBuildTool;

public readonly partial record struct Architecture(string Name, string Family, int Bits, ProcessArch Process)
{
    public static Architecture X64 { get; } = new("x86_64", "x86", 64, ProcessArch.X64);
    public static Architecture X86 { get; } = new("x86_32", "x86", 32, ProcessArch.X86);
    public static Architecture Arm64 { get; } = new("arm64", "arm", 64, ProcessArch.Arm64);
    public static Architecture Arm32 { get; } = new("arm32", "arm", 32, ProcessArch.Arm);

    internal IEnumerable<string> Aliases => Process switch
    {
        ProcessArch.X64 => [Name, "x64", "amd64"],
        ProcessArch.X86 => [Name, "x86", "i386", "i486", "i586", "i686", "Win32"],
        ProcessArch.Arm64 => [Name, "aarch64"],
        ProcessArch.Arm => [Name, "arm", "armv7", "armv7l", "armv7-a", "ARMV7A"],
        _ => [Name, Process.ToString()]
    };

    // Used only when CMake cannot identify the compiler's output architecture directly.
    internal string CompilerTest => Process switch
    {
        ProcessArch.X64 => "defined(__x86_64__) || defined(_M_X64)",
        ProcessArch.X86 => "defined(__i386__) || defined(_M_IX86)",
        ProcessArch.Arm64 => "defined(__aarch64__) || defined(_M_ARM64)",
        ProcessArch.Arm => "defined(__arm__) || defined(_M_ARM)",
        _ => throw new InvalidOperationException($"Missing architecture test for '{Name}'.")
    };

    internal static IEnumerable<string> Names => BuildPlatformFactory.Architectures.Values
        .SelectMany(arch => new[] { arch.Name, arch.Process.ToString().ToLowerInvariant() })
        .Distinct().Order(StringComparer.Ordinal);
    public static bool TryParse(string name, out Architecture architecture) =>
        BuildPlatformFactory.Architectures.TryGetValue(name, out architecture);

    public override string ToString() => Name;
}
