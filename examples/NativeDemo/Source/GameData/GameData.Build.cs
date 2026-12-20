using System.IO;

public class GameData : ModuleRules
{
    public override void Configure()
    {
        if (Target.Platform != DesktopPlatform.Windows)
        {
            SystemLibraries.Add("sqlite3");
            return;
        }
        var sqlite = Path.Combine(ProjectDirectory, "ThirdParty", "SQLite");
        var platform = DesktopPlatform.WindowsBinaryDirectory(Target.Architecture);
        PrivateIncludePaths.Add(Path.Combine(sqlite, "include"));
        PrivateLibraries.Add(Path.Combine(sqlite, "lib", platform, "sqlite3.lib"));
        RuntimeDependencies.Add(Path.Combine(sqlite, "bin", platform, "sqlite3.dll"));
    }
}
