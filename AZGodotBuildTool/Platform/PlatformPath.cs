namespace AZGodotBuildTool;

// Absolute target SDK paths must not be resolved relative to the host project.
internal sealed class PlatformPath(Func<string, bool> isTargetAbsolute, Func<BuildTarget, string>? binaryDirectory = null)
{
    public bool IsForeignAbsolute(string path) => isTargetAbsolute(path) && !Path.IsPathFullyQualified(path);

    public string Resolve(string path, string baseDirectory) =>
        IsForeignAbsolute(path) ? path : Path.GetFullPath(path, baseDirectory);

    public string ConfigPath(string parent, BuildTarget target) =>
        Path.Combine(parent, target.Key, target.Type.ToString(), target.Configuration);

    public string BinaryFolder(BuildTarget target) =>
        $"Binaries/{binaryDirectory?.Invoke(target) ?? target.Key}/{target.Type}/{target.Configuration}";
}
