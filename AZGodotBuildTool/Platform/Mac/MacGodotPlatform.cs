namespace AZGodotBuildTool;

internal sealed class MacGodotPlatform : GodotPlatform
{
    public override void AddFeatures(HashSet<string> features, BuildTarget target) => features.Add("universal");

    public override bool LibraryExists(string path) => base.LibraryExists(path) ||
        (path.EndsWith(".framework", StringComparison.Ordinal) && Directory.Exists(path));

    public override string RuntimeDestination => "Contents/Frameworks";
}
