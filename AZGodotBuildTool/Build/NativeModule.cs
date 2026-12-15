namespace AZGodotBuildTool;

internal sealed class NativeModule(string root)
{
    public string Root { get; } = root;
    public string Name => Path.GetFileName(Root);
    public string RulesFile => Path.Combine(Root, Name + ".Build.cs");
    public List<string> Headers { get; } = [];
    public string? RegistrationSource { get; set; }
    public List<string> Sources { get; } = [];
    public ModuleRules Rules { get; set; } = new();
    public List<string> IncludeDirectories { get; } = [];

    public string ResolvePath(string path)
    {
        // A Unix SDK path in a target rule must stay a Unix path when generating on Windows.
        if (BuildHostPlatform.Current.Platform == DesktopPlatform.Windows && path.StartsWith('/') && Rules.Target.Platform != DesktopPlatform.Windows)
        {
            return path;
        }
        return Path.GetFullPath(path, Root);
    }
}
