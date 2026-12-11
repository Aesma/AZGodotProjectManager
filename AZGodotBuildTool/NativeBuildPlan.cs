namespace AZGodotBuildTool;

internal sealed record NativeProduct(NativeLibrary Owner, string TargetName, NativeLibrary[] Members)
{
    public IEnumerable<NativeModule> Modules => Members.SelectMany(library => library.Modules);
    public string RegistrationFile(GodotProject project, BuildTarget target) =>
        Path.Combine(target.ConfigPath(Path.Combine(project.BuildDirectory, "generated")), TargetName, "register_types.cpp");
}

internal sealed record NativeBuildPlan(List<NativeProduct> Products, List<NativeProduct> Deployment)
{
    public static NativeBuildPlan Create(GodotProject project, List<NativeLibrary> libraries, BuildTarget target)
    {
        ModuleRulesLoader.Load(project, libraries, target);
        var owners = new Dictionary<string, NativeLibrary>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in libraries)
        {
            foreach (var module in library.Modules)
            {
                owners.Add(module.Name, library);
            }
        }

        var dependencies = libraries.ToDictionary(library => library, library => library.Modules
            .SelectMany(module => module.Rules.PublicDependencies.Concat(module.Rules.PrivateDependencies))
            .Select(name => owners[name]).Where(owner => owner != library).ToHashSet());
        var neighbors = dependencies.ToDictionary(pair => pair.Key, pair => pair.Value.ToHashSet());
        foreach (var (library, required) in dependencies)
        {
            foreach (var dependency in required)
            {
                neighbors[dependency].Add(library);
            }
        }

        var products = new List<NativeProduct>();
        var standalone = new Dictionary<NativeLibrary, NativeProduct>();
        foreach (var library in libraries)
        {
            string id = StandaloneName(library, libraries);
            var product = new NativeProduct(library, id, Reachable(library, dependencies));
            products.Add(product);
            standalone.Add(library, product);
        }

        // Members of a dependency cycle have the same transitive closure. Only an incoming
        // edge from outside that cycle makes those libraries dependencies of another consumer.
        var consumed = new HashSet<NativeLibrary>();
        foreach (var (library, required) in dependencies)
        {
            foreach (var dependency in required)
            {
                if (!standalone[dependency].Members.Contains(library))
                {
                    consumed.UnionWith(standalone[dependency].Members);
                }
            }
        }

        var deployment = new List<NativeProduct>();
        var assigned = new HashSet<NativeLibrary>();
        foreach (var library in libraries)
        {
            if (assigned.Contains(library))
            {
                continue;
            }
            var group = Reachable(library, neighbors);
            assigned.UnionWith(group);
            // Prefer the game, then a top-level consumer. A dependency cycle has no preferred member.
            var owner = group.OrderBy(member => member.IsAddon)
                .ThenBy(consumed.Contains)
                .ThenBy(member => member.Name, StringComparer.Ordinal).First();
            var active = standalone[owner];
            if (active.Members.Length != group.Length)
            {
                // Multiple consumers share a dependency. Keep the owner's standalone product as well.
                string id = active.TargetName + ".merged";
                active = new NativeProduct(owner, id, group);
                products.Add(active);
            }
            deployment.Add(active);
        }
        return new(products, deployment);
    }

    // A game and an addon can share a directory name. Keep their internal targets distinct.
    internal static string StandaloneName(NativeLibrary library, IReadOnlyList<NativeLibrary> libraries) =>
        libraries.Any(other => other != library && other.Name.Equals(library.Name, StringComparison.OrdinalIgnoreCase))
            ? library.Name + (library.IsAddon ? ".addon" : ".project") : library.Name;

    private static NativeLibrary[] Reachable(NativeLibrary root, Dictionary<NativeLibrary, HashSet<NativeLibrary>> edges)
    {
        var found = new HashSet<NativeLibrary> { root };
        var pending = new Stack<NativeLibrary>();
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
        return found.OrderBy(library => library.Name, StringComparer.Ordinal).ThenBy(library => library.IsAddon).ToArray();
    }
}
