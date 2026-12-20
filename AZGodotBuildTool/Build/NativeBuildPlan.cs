namespace AZGodotBuildTool;

internal sealed class NativeBuildPlan
{
    // Discovery objects are shared across configurations. All target-dependent data lives in the plan.
    private readonly IReadOnlyDictionary<NativeModule, ModuleRules> rules;
    private readonly Dictionary<string, NativeModule> modules;
    private readonly Dictionary<(NativeProduct Product, NativeModule? Module), CppCompileEnvironment> compileEnvironments = [];
    private readonly Dictionary<NativeProduct, LinkEnvironment> linkEnvironments = [];
    private readonly Dictionary<NativeModule, string?> registrationSources = [];

    public TargetRules TargetRules { get; }
    public BuildTarget Target => TargetRules.Target;
    public List<NativeProduct> Products { get; } = [];
    public IReadOnlyDictionary<NativeLibrary, NativeProduct> StandaloneProducts { get; }
    public List<NativeProduct> Deployment { get; } = [];
    public CppCompileEnvironment GlobalCompileEnvironment { get; }
    public LinkEnvironment GlobalLinkEnvironment { get; }

    private NativeBuildPlan(BuildTarget target, IReadOnlyDictionary<NativeModule, ModuleRules> rules,
        List<NativeLibrary> libraries)
    {
        var platform = BuildPlatform.Get(target.Platform);
        TargetRules = platform.CreateTargetRules(target);
        this.rules = rules;
        modules = libraries.SelectMany(library => library.Modules).ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);

        StandaloneProducts = CreateProducts(libraries);
        GlobalCompileEnvironment = CreateGlobalCompileEnvironment();
        GlobalLinkEnvironment = CreateGlobalLinkEnvironment();
        platform.SetUpEnvironment(TargetRules, GlobalCompileEnvironment, GlobalLinkEnvironment);
        foreach (var product in Products)
        {
            var productEnvironment = product.CreateCompileEnvironment(GlobalCompileEnvironment);
            compileEnvironments.Add((product, null), productEnvironment);
            foreach (var module in product.Modules)
            {
                var environment = module.CreateCompileEnvironment(productEnvironment, rules[module], this);
                compileEnvironments.Add((product, module), environment);
            }
            linkEnvironments.Add(product, product.CreateLinkEnvironment(GlobalLinkEnvironment, this));
        }
    }

    public static NativeBuildPlan Create(GodotProject project, List<NativeLibrary> libraries, BuildTarget target) =>
        new(target, ModuleRulesLoader.Load(project, libraries, target), libraries);

    private CppCompileEnvironment CreateGlobalCompileEnvironment() => new()
    {
        CppStandard = CppCompileEnvironment.ValidateStandard(TargetRules.CppStandard, $"Target {Target.Feature}")
    };

    private static LinkEnvironment CreateGlobalLinkEnvironment() => new();

    public ModuleRules GetRules(NativeModule module) => rules[module];
    // The product entry owns register_types.cpp. Shared modules have one entry per consuming binary.
    public CppCompileEnvironment GetCompileEnvironment(NativeProduct product, NativeModule? module = null) =>
        compileEnvironments[(product, module)];
    public LinkEnvironment GetLinkEnvironment(NativeProduct product) => linkEnvironments[product];
    public string? GetRegistrationSource(NativeModule module) => registrationSources.GetValueOrDefault(module);
    public void SetRegistrationSource(NativeModule module, string? source) => registrationSources[module] = source;

    public NativeModule ResolveDependency(NativeModule requester, string name)
    {
        if (!modules.TryGetValue(name, out var dependency))
        {
            throw new InvalidOperationException($"{requester.RulesFile}: unknown module '{name}'.");
        }
        return dependency;
    }

    private IReadOnlyDictionary<NativeLibrary, NativeProduct> CreateProducts(List<NativeLibrary> libraries)
    {
        var dependencies = modules.Values.ToDictionary(module => module, module => rules[module].PublicDependencies
            .Concat(rules[module].PrivateDependencies).Select(name => ResolveDependency(module, name)).ToHashSet());
        CheckForCycles(dependencies);
        var closures = modules.Values.ToDictionary(module => module, module => Reachable(module, dependencies));

        // Standalone packages follow outgoing dependencies only, starting from every module of the owner.
        var standalone = new Dictionary<NativeLibrary, NativeProduct>();
        foreach (var library in libraries)
        {
            var required = library.Modules.SelectMany(module => closures[module]).Distinct();
            var product = new NativeProduct(library, StandaloneName(library, libraries), Ordered(required));
            Products.Add(product);
            standalone.Add(library, product);
        }

        foreach (var (owner, group) in DeploymentGroups(libraries, dependencies))
        {
            var active = standalone[owner];
            if (!group.SetEquals(active.Modules))
            {
                // An owner can deploy a subset of its own modules, or additional modules from another consumer.
                active = new NativeProduct(owner, active.TargetName + ".merged", Ordered(group));
                Products.Add(active);
            }
            Deployment.Add(active);
        }
        return standalone.AsReadOnly();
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
