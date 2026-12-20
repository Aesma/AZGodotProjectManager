namespace AZGodotBuildTool;

internal sealed class WindowsProjectGenerator : PlatformProjectGenerator
{
    public override bool SupportsVisualStudio => true;

    // Used before Configure and when the backend has no VS platform name.
    public override string ArchitectureName(Architecture architecture) =>
        architecture == Architecture.X64 ? "x64" :
        architecture == Architecture.Arm64 ? "ARM64" :
        architecture == Architecture.X86 ? "Win32" :
        architecture == Architecture.Arm32 ? "ARM" :
        throw new InvalidOperationException($"Unknown Visual Studio platform for '{architecture}'.");
}
