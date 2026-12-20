namespace AZGodotBuildTool;

internal sealed class LinkEnvironment
{
    public List<string> RuntimeSearchPaths { get; } = [];
    public List<string> RuntimeDependencies { get; } = [];
    public List<string> LibraryFiles { get; } = [];
    public List<string> SystemLibraries { get; } = [];

    public LinkEnvironment() { }

    public LinkEnvironment(LinkEnvironment other)
    {
        RuntimeSearchPaths.AddRange(other.RuntimeSearchPaths);
        RuntimeDependencies.AddRange(other.RuntimeDependencies);
        LibraryFiles.AddRange(other.LibraryFiles);
        SystemLibraries.AddRange(other.SystemLibraries);
    }
}
