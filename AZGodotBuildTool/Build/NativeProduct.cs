namespace AZGodotBuildTool;

internal sealed record NativeProduct(NativeLibrary Owner, string TargetName, NativeModule[] Modules)
{
    public LinkEnvironment CreateLinkEnvironment(LinkEnvironment global, NativeBuildPlan plan)
    {
        var environment = new LinkEnvironment(global);
        var files = new HashSet<string>(environment.LibraryFiles, StringComparer.Ordinal);
        var systems = new HashSet<string>(environment.SystemLibraries, StringComparer.Ordinal);
        foreach (var module in Modules)
        {
            var rules = plan.GetRules(module);
            foreach (string path in rules.PrivateLibraries)
            {
                string file = module.ResolvePath(path, plan.Target);
                if (files.Add(file))
                {
                    environment.LibraryFiles.Add(file);
                }
            }
            foreach (string system in rules.SystemLibraries)
            {
                if (systems.Add(system))
                {
                    environment.SystemLibraries.Add(system);
                }
            }
        }
        return environment;
    }

    public string RegistrationFile(GodotProject project, BuildTarget target) =>
        Path.Combine(BuildPaths.GeneratedDirectory(project, target), TargetName, "register_types.cpp");
}
