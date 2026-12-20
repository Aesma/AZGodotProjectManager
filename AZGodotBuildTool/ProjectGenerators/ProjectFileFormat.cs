namespace AZGodotBuildTool;

// Factories resolve aliases to a canonical name before requests are deduplicated.
internal readonly partial record struct ProjectFileFormat(string Name)
{
    public override string ToString() => Name;
}
