namespace AZGodotBuildTool;

internal sealed class CppCompileEnvironment
{
    public bool UseStaticCrt { get; set; }
    public List<string> IncludeDirectories { get; } = [];
    public List<string> Definitions { get; } = [];

    public CppCompileEnvironment() { }

    public CppCompileEnvironment(CppCompileEnvironment other)
    {
        UseStaticCrt = other.UseStaticCrt;
        IncludeDirectories.AddRange(other.IncludeDirectories);
        Definitions.AddRange(other.Definitions);
    }
}
