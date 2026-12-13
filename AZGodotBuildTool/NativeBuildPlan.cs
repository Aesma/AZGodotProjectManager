namespace AZGodotBuildTool;

internal sealed record NativeProduct(NativeLibrary Owner, string TargetName, NativeModule[] Modules)
{
    public string RegistrationFile(GodotProject project, BuildTarget target) =>
        Path.Combine(target.ConfigPath(Path.Combine(project.BuildDirectory, "generated")), TargetName, "register_types.cpp");
}

internal sealed record NativeBuildPlan(List<NativeProduct> Products, List<NativeProduct> Deployment)
{
    public static NativeBuildPlan Create(GodotProject project, List<NativeLibrary> libraries, BuildTarget target)
    {
        ModuleRulesLoader.Load(project, libraries, target);
        var modules = libraries.SelectMany(library => library.Modules).ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);
        var dependencies = modules.Values.ToDictionary(module => module, module => module.Rules.PublicDependencies
            .Concat(module.Rules.PrivateDependencies).Select(name => modules[name]).ToHashSet());
        CheckForCycles(dependencies);
        var closures = modules.Values.ToDictionary(module => module, module => Reachable(module, dependencies));

        // Standalone packages follow outgoing dependencies only, starting from every module of the owner.
        var products = new List<NativeProduct>();
        var standalone = new Dictionary<NativeLibrary, NativeProduct>();
        foreach (var library in libraries)
        {
            var required = library.Modules.SelectMany(module => closures[module]).Distinct();
            var product = new NativeProduct(library, StandaloneName(library, libraries), Ordered(required));
            products.Add(product);
            standalone.Add(library, product);
        }

        var deployment = new List<NativeProduct>();
        foreach (var (owner, group) in DeploymentGroups(libraries, dependencies))
        {
            var active = standalone[owner];
            if (!group.SetEquals(active.Modules))
            {
                // An owner can deploy a subset of its own modules, or additional modules from another consumer.
                active = new NativeProduct(owner, active.TargetName + ".merged", Ordered(group));
                products.Add(active);
            }
            deployment.Add(active);
        }
        return new(products, deployment);
    }

    private static void CheckForCycles(Dictionary<NativeModule, HashSet<NativeModule>> dependencies)
    {
        var completed = new HashSet<NativeModule>();
        var path = new List<NativeModule>();
        var visiting = new Dictionary<NativeModule, int>();

        void Visit(NativeModule module)
        {
            if (completed.Contains(module))
            {
                return;
            }
            if (visiting.TryGetValue(module, out int start))
            {
                var cycle = path.Skip(start).Append(module).Select(member => member.Name);
                throw new InvalidOperationException($"Circular module dependency detected: {string.Join(" -> ", cycle)}");
            }

            visiting.Add(module, path.Count);
            path.Add(module);
            foreach (var dependency in dependencies[module])
            {
                Visit(dependency);
            }
            path.RemoveAt(path.Count - 1);
            visiting.Remove(module);
            completed.Add(module);
        }

        foreach (var module in dependencies.Keys)
        {
            Visit(module);
        }
    }

    private static Dictionary<NativeLibrary, HashSet<NativeModule>> DeploymentGroups(
        List<NativeLibrary> libraries, Dictionary<NativeModule, HashSet<NativeModule>> dependencies)
    {
        var owners = new Dictionary<NativeModule, NativeLibrary>();
        foreach (var library in libraries)
        {
            foreach (var module in library.Modules)
            {
                owners.Add(module, library);
            }
        }

        // Follow both directions for deployment so all consumers of a shared module register it once.
        var neighbors = dependencies.ToDictionary(pair => pair.Key, pair => pair.Value.ToHashSet());
        var consumed = new HashSet<NativeModule>();
        foreach (var (module, required) in dependencies)
        {
            foreach (var dependency in required)
            {
                neighbors[dependency].Add(module);
                consumed.Add(dependency);
            }
        }

        var groups = new Dictionary<NativeLibrary, HashSet<NativeModule>>();
        var assigned = new HashSet<NativeModule>();
        foreach (var module in dependencies.Keys)
        {
            if (assigned.Contains(module))
            {
                continue;
            }
            var component = Reachable(module, neighbors);
            assigned.UnionWith(component);
            var host = component.OrderBy(member => owners[member].IsAddon)
                .ThenBy(consumed.Contains)
                .ThenBy(member => owners[member].Name, StringComparer.Ordinal).First();
            var owner = owners[host];
            // Independent components with the same host share its single .gdextension file.
            if (!groups.TryAdd(owner, component))
            {
                groups[owner].UnionWith(component);
            }
        }
        return groups;
    }

    // A game and an addon can share a directory name. Keep their internal targets distinct.
    internal static string StandaloneName(NativeLibrary library, IReadOnlyList<NativeLibrary> libraries) =>
        libraries.Any(other => other != library && other.Name.Equals(library.Name, StringComparison.OrdinalIgnoreCase))
            ? library.Name + (library.IsAddon ? ".addon" : ".project") : library.Name;

    private static NativeModule[] Ordered(IEnumerable<NativeModule> modules) =>
        modules.OrderBy(module => module.Name, StringComparer.Ordinal).ToArray();

    private static HashSet<NativeModule> Reachable(NativeModule root,
        Dictionary<NativeModule, HashSet<NativeModule>> edges)
    {
        var found = new HashSet<NativeModule> { root };
        var pending = new Stack<NativeModule>();
        pending.Push(root);
        while (pending.TryPop(out var next))
        {
            foreach (var adjacent in edges[next])
            {
                if (found.Add(adjacent))
                {
                    pending.Push(adjacent);
                }
            }
        }
        return found;
    }
}
