using ProcessArch = System.Runtime.InteropServices.Architecture;

namespace AZGodotBuildTool;

public readonly partial record struct Architecture(string Name, string Family, int Bits, ProcessArch Process)
{
    public static Architecture X64 { get; } = new("x86_64", "x86", 64, ProcessArch.X64);
    public static Architecture Arm64 { get; } = new("arm64", "arm", 64, ProcessArch.Arm64);

    internal IEnumerable<string> Aliases => new[] { Name, Process.ToString().ToLowerInvariant() };
    internal static IEnumerable<string> Names => BuildPlatformFactory.Architectures.Keys.Order(StringComparer.Ordinal);
    public static bool TryParse(string name, out Architecture architecture) =>
        BuildPlatformFactory.Architectures.TryGetValue(name, out architecture);

    public override string ToString() => Name;
}
