namespace AZGodotBuildTool;

internal sealed record NativeProduct(NativeLibrary Owner, string TargetName, NativeModule[] Modules)
{
    public string RegistrationFile(GodotProject project, BuildTarget target) =>
        Path.Combine(target.ConfigPath(Path.Combine(project.BuildDirectory, "generated")), TargetName, "register_types.cpp");
}
