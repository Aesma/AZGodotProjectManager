namespace AZGodotBuildTool;

internal static class BuildPaths
{
    // Keep the existing Win64 tree so clean/rebuild also work with earlier projects.
    private static bool IsWin64(BuildTarget target) =>
        target.Platform == DesktopPlatform.Windows && target.Architecture == "x86_64";

    public static string ConfigPath(string parent, BuildTarget target) => IsWin64(target)
        ? Path.Combine(parent, target.Configuration) : Path.Combine(parent, target.Key, target.Configuration);

    public static string CMakeDirectory(GodotProject project, BuildTarget target) =>
        ConfigPath(Path.Combine(project.BuildDirectory, "cmake"), target);

    public static string NativeDirectory(GodotProject project, BuildTarget target) =>
        ConfigPath(Path.Combine(project.BuildDirectory, "native", project.ApiVersion), target);

    public static string GeneratedDirectory(GodotProject project, BuildTarget target) =>
        ConfigPath(Path.Combine(project.BuildDirectory, "generated"), target);

    public static string RulesDirectory(GodotProject project, string targetName) =>
        Path.Combine(project.BuildDirectory, "rules", BuildHostPlatform.Current.Platform.ToString(), targetName);

    public static string IdeDirectory(GodotProject project) =>
        Path.Combine(project.BuildDirectory, "ide");

    public static string StageRoot(GodotProject project) =>
        Path.Combine(project.BuildDirectory, "stage");

    public static string StageDirectory(GodotProject project, BuildTarget target) =>
        ConfigPath(Path.Combine(StageRoot(project), project.ApiVersion), target);

    public static string StagedBinary(GodotProject project, NativeProduct product, BuildTarget target) =>
        Path.Combine(StageDirectory(project, target), product.TargetName, product.Owner.BinaryName(target));

    // Manifest paths use forward slashes on every host.
    public static string BinaryFolder(BuildTarget target) =>
        IsWin64(target) ? "Binaries/Win64" : "Binaries/" + target.Key;

    public static string LegacyAddonFolder(BuildTarget target) =>
        IsWin64(target) ? "bin" : "bin/" + target.Key;
}
