namespace AZGodotBuildTool;

// Concrete names are declared by their platform modules.
public readonly partial record struct DesktopPlatform(string Name)
{
    public static bool TryParse(string name, out DesktopPlatform platform)
    {
        if (BuildPlatformFactory.Platforms.TryGetValue(name, out var registered))
        {
            platform = registered.Platform;
            return true;
        }
        platform = default;
        return false;
    }

    public override string ToString() => Name;
}
