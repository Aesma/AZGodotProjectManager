namespace AZGodotBuildTool;

internal sealed class LinuxGodotPlatform : GodotPlatform
{
    public override void AddFeatures(HashSet<string> features, BuildTarget target) => features.Add("linuxbsd");
}
