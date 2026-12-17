namespace AZGodotBuildTool;

internal sealed class LinkEnvironment
{
    public string? RuntimeSearchPath { get; set; }
    public List<string> LibraryFiles { get; } = [];
    public List<string> SystemLibraries { get; } = [];

    public LinkEnvironment() { }

    public LinkEnvironment(LinkEnvironment other)
    {
        RuntimeSearchPath = other.RuntimeSearchPath;
        LibraryFiles.AddRange(other.LibraryFiles);
        SystemLibraries.AddRange(other.SystemLibraries);
    }
}
