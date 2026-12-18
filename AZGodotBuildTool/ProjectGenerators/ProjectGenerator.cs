namespace AZGodotBuildTool;

internal abstract class ProjectGenerator
{
    public abstract IReadOnlyList<string> Configurations { get; }

    public abstract void Generate(
        GodotProject project,
        IReadOnlyList<NativeLibrary> libraries,
        IReadOnlyDictionary<string, IdeBuildSettings> settings);
}
