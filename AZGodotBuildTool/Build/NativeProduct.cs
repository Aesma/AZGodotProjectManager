using System.Text.RegularExpressions;

namespace AZGodotBuildTool;

internal sealed record NativeProduct(NativeLibrary Owner, string TargetName, NativeModule[] Modules)
{
    public CppCompileEnvironment CreateCompileEnvironment(CppCompileEnvironment global) =>
        new(global)
        {
            ExportDefinition = Regex.Replace(TargetName, "[^a-zA-Z0-9_]", "_") + "_EXPORTS"
        };

    public LinkEnvironment CreateLinkEnvironment(LinkEnvironment global, NativeBuildPlan plan)
    {
        var environment = new LinkEnvironment(global);
        var files = new HashSet<string>(environment.LibraryFiles, StringComparer.Ordinal);
        var systems = new HashSet<string>(environment.SystemLibraries, StringComparer.Ordinal);
        var runtime = new HashSet<string>(environment.RuntimeDependencies, StringComparer.Ordinal);
        foreach (var module in Modules)
        {
            var rules = plan.GetRules(module);
            foreach (string path in rules.PrivateLibraries)
            {
                string file = module.ResolvePath(path, plan.Target);
                plan.CheckRuntimeInput(module, file);
                if (files.Add(file))
                {
                    environment.LibraryFiles.Add(file);
                }
            }
            foreach (string path in rules.RuntimeDependencies)
            {
                string file = module.ResolvePath(path, plan.Target);
                plan.CheckRuntimeInput(module, file);
                if (runtime.Add(file))
                {
                    environment.RuntimeDependencies.Add(file);
                }
            }
            foreach (string system in rules.SystemLibraries)
            {
                if (system.Contains('/') || system.Contains('\\'))
                {
                    plan.CheckRuntimeInput(module, module.ResolvePath(system, plan.Target));
                }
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
