namespace AZGodotBuildTool;

internal static class BuildPaths
{
    public static string ConfigPath(string parent, BuildTarget target) =>
        BuildPlatform.Get(target.Platform).Paths.ConfigPath(parent, target);

    public static string CMakeDirectory(GodotProject project, BuildTarget target, string identity) =>
        Path.Combine(ConfigPath(Path.Combine(project.BuildDirectory, "cmake", project.ApiVersion), target), identity);

    public static string NativeDirectory(GodotProject project, BuildTarget target) =>
        ConfigPath(Path.Combine(project.BuildDirectory, "native", project.ApiVersion), target);

    public static string GeneratedDirectory(GodotProject project, BuildTarget target) =>
        ConfigPath(Path.Combine(project.BuildDirectory, "generated", project.ApiVersion), target);

    public static string RulesDirectory(GodotProject project, string targetName) =>
        Path.Combine(project.BuildDirectory, "rules", BuildHostPlatform.Current.Platform.ToString(), targetName);

    public static string IdeDirectory(GodotProject project) =>
        Path.Combine(project.BuildDirectory, "ide");

    public static string VisualStudioDirectory(GodotProject project, BuildTarget target) =>
        Path.Combine(IdeDirectory(project), target.Type.ToString());

    public static string DeploymentOwner(GodotProject project, BuildTarget target) =>
        Path.Combine(ConfigPath(Path.Combine(project.BuildDirectory, "deployed"), target), "toolchain");

    public static string StageRoot(GodotProject project) =>
        Path.Combine(project.BuildDirectory, "stage");

    public static string StageDirectory(GodotProject project, BuildTarget target) =>
        ConfigPath(Path.Combine(StageRoot(project), project.ApiVersion), target);

    public static string StagedBinary(GodotProject project, NativeProduct product, BuildTarget target) =>
        Path.Combine(StageDirectory(project, target), product.TargetName, product.Owner.BinaryName(target));

    // Prevent Runtime rules from importing a previously staged or deployed Editor binary.
    public static bool IsEditorDirectory(string path)
    {
        var comparer = BuildHostPlatform.Current.PathComparer;
        if (!comparer.Equals(Path.GetFileName(path), nameof(TargetType.Editor)))
        {
            return false;
        }
        string? parent = Path.GetDirectoryName(Path.GetDirectoryName(path));
        if (comparer.Equals(Path.GetFileName(parent), "Binaries"))
        {
            return true;
        }
        var category = Path.GetDirectoryName(parent);
        return comparer.Equals(Path.GetFileName(Path.GetDirectoryName(category)), ".build") &&
            Path.GetFileName(category) is "native" or "stage" or "cmake" or "generated";
    }

    public static string BinaryFolder(BuildTarget target) =>
        BuildPlatform.Get(target.Platform).Paths.BinaryFolder(target);
}
