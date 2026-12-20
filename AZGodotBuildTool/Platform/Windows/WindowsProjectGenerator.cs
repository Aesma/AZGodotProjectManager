namespace AZGodotBuildTool;

internal sealed class WindowsProjectGenerator : PlatformProjectGenerator
{
    public override string ArchitectureName(Architecture architecture) => architecture == Architecture.X64
        ? "x64" : throw new InvalidOperationException($"Unsupported Windows architecture '{architecture}'.");
}
