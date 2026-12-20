namespace AZGodotBuildTool;

internal abstract class ProjectGenerator
{
    public abstract ProjectFileFormat Format { get; }
    public virtual IReadOnlyList<string> Aliases => [];
    public virtual bool RequiresCompilationModel => true;

    // A reserved format declares no configurations and can never be selected.
    public virtual IReadOnlyList<string> Configurations => [];
    public virtual bool SupportsTarget(BuildTarget target) => false;

    public virtual void Generate(GodotProject project, BuildTarget target,
        IReadOnlyList<NativeLibrary> libraries, IReadOnlyDictionary<string, IdeBuildSettings> settings) =>
        throw new InvalidOperationException($"Project format '{Format}' is not implemented.");
}
