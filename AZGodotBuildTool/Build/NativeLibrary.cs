namespace AZGodotBuildTool;

internal sealed record NativeLibrary(string Name, string Destination, bool IsAddon,
    List<NativeModule> Modules)
{
    public IEnumerable<string> Headers => Modules.SelectMany(module => module.Headers);
    public IEnumerable<string> Sources => Modules.SelectMany(module => module.Sources);
    public static NativeLibrary FromDirectory(string directory, bool addon)
    {
        string name = Path.GetFileName(directory);
        return new(name, directory, addon, []);
    }

    public string Symbol => $"{Name}_init";
    public string Manifest => Path.Combine(Destination, Name + ".gdextension");
    public static string BinaryFolder(BuildTarget target)
    {
        string platform = target.Platform == DesktopPlatform.Windows && target.Architecture == "x86_64"
            ? "Win64" : target.Key;
        return "Binaries/" + platform;
    }
    public string BinaryName(BuildTarget target) => Name + target.Suffix;
}
