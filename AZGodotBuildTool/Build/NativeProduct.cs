namespace AZGodotBuildTool;

internal sealed record NativeProduct(NativeLibrary Owner, string TargetName, NativeModule[] Modules)
{
    public string RegistrationFile(GodotProject project, BuildTarget target) =>
        Path.Combine(BuildPaths.GeneratedDirectory(project, target), TargetName, "register_types.cpp");
}
