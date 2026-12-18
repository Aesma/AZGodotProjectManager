namespace AZGodotBuildTool;

internal sealed class NativeModule(string root)
{
    public string Root { get; } = root;
    public string Name => Path.GetFileName(Root);
    public string RulesFile => Path.Combine(Root, Name + ".Build.cs");
    public List<string> Headers { get; } = [];
    public List<string> Sources { get; } = [];

    public CppCompileEnvironment CreateCompileEnvironment(CppCompileEnvironment global, ModuleRules rules,
        NativeBuildPlan plan)
    {
        var environment = new CppCompileEnvironment(global)
        {
            CppStandard = CppCompileEnvironment.ValidateStandard(rules.CppStandard ?? global.CppStandard, RulesFile)
        };
        var includes = environment.IncludeDirectories;
        includes.Add(Root);
        foreach (string directory in new[] { "Public", "Private" }.Select(d => Path.Combine(Root, d)))
        {
            if (Directory.Exists(directory))
            {
                includes.Add(directory);
            }
        }
        includes.AddRange(rules.PrivateIncludePaths.Select(path => ResolvePath(path, plan.Target)));

        // Direct dependencies expose their public interface. Only public edges carry it further.
        var visited = new HashSet<string>();
        void ImportPublic(string name, NativeModule requester)
        {
            if (!visited.Add(name))
            {
                return;
            }
            var dependency = plan.ResolveDependency(requester, name);
            string directory = Path.Combine(dependency.Root, "Public");
            if (Directory.Exists(directory))
            {
                includes.Add(directory);
            }
            foreach (string inherited in plan.GetRules(dependency).PublicDependencies)
            {
                ImportPublic(inherited, dependency);
            }
        }
        foreach (string name in rules.PrivateDependencies.Concat(rules.PublicDependencies))
        {
            ImportPublic(name, this);
        }
        environment.Definitions.AddRange(rules.PrivateDefinitions);
        return environment;
    }

    public string ResolvePath(string path, BuildTarget target)
    {
        // A Unix SDK path in a target rule must stay a Unix path when generating on Windows.
        if (BuildHostPlatform.Current.Platform == DesktopPlatform.Windows && path.StartsWith('/') && target.Platform != DesktopPlatform.Windows)
        {
            return path;
        }
        return Path.GetFullPath(path, Root);
    }
}
