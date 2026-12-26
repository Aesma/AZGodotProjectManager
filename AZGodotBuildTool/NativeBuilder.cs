namespace AZGodotBuildTool;

internal sealed class NativeBuilder
{
    private readonly BuildToolChain toolChain;
    private readonly List<NativeLibrary> libraries;
    private readonly ModuleRulesLoader rules;
    private readonly bool exportBackend;
    private readonly List<ProjectGenerator> generators = [];
    private BuildTarget Target => toolChain.Target;

    public NativeBuilder(BuildToolChain toolChain, IReadOnlySet<ProjectFileFormat> formats, List<NativeLibrary> libraries, ModuleRulesLoader rules)
    {
        this.toolChain = toolChain;
        this.libraries = libraries;
        this.rules = rules;
        foreach (var format in formats)
        {
            if (format.Name == toolChain.BackendName)
            {
                exportBackend = true;
                continue;
            }
            var generator = ProjectGeneratorFactory.Create(format);
            if (!generator.SupportsTarget(Target))
            {
                throw new InvalidOperationException($"Project format '{format}' does not support {Target.Key} on this host.");
            }
            generators.Add(generator);
        }
    }

    public void Generate(GodotProject project)
    {
        var requested = generators.Where(g => g.RequiresCompilationModel && libraries.Count > 0)
            .SelectMany(g => g.Configurations).Distinct(StringComparer.Ordinal).ToArray();
        var configurations = exportBackend ? requested.Union([Target.Configuration], StringComparer.Ordinal) : requested;
        GodotCppSDK? sdk = null;
        IReadOnlyList<NativeLibrary> activeLibraries = libraries;
        ExtensionManifest.CheckDestinations(libraries);

        var settings = new Dictionary<string, IdeBuildSettings>();

        // Backend export and project generators share a single preparation per configuration.
        foreach (var config in configurations)
        {
            var variant = Target with { Configuration = config };
            var chain = variant == Target ? toolChain : BuildPlatform.Get(variant.Platform).CreateToolChain(variant);
            var plan = CreatePlan(project, variant);
            activeLibraries = plan.StandaloneProducts.Keys.ToArray();
            bool requireModel = activeLibraries.Count > 0 && requested.Contains(config, StringComparer.Ordinal);
            if (activeLibraries.Count == 0 && !exportBackend)
            {
                continue;
            }
            sdk ??= GodotCppSDK.Resolve(project, validate: !Target.ExportOnly && activeLibraries.Count > 0);
            var prepared = chain.Prepare(project, plan, sdk, generateBindings: true, requireModel);
            if (requireModel)
            {
                var model = prepared.Compilation ??
                    throw new InvalidOperationException($"Missing compilation data for {variant.Feature}.");
                settings.Add(config, IdeBuildSettings.Create(plan, model));
            }
            if (exportBackend && config == Target.Configuration)
            {
                Console.WriteLine($"{chain.BackendName} project: {prepared.ProjectFile}");
                if (Target.ExportOnly && activeLibraries.Count > 0)
                {
                    Console.WriteLine($"Configure on {Target.Key} to resolve the toolchain.");
                }
                if (prepared.CompilationDatabase != null)
                {
                    Console.WriteLine($"Compilation database: {prepared.CompilationDatabase}");
                }
            }
        }
        foreach (var generator in generators)
        {
            var selected = settings.Where(pair => generator.RequiresCompilationModel && generator.Configurations.Contains(pair.Key))
                .ToDictionary().AsReadOnly();
            generator.Generate(project, Target, activeLibraries, selected);
        }
        if (activeLibraries.Count == 0)
        {
            Console.WriteLine("No native modules found.");
        }
    }

    public void Build(GodotProject project) => BuildCore(project, rebuild: false);
    public void Rebuild(GodotProject project) => BuildCore(project, rebuild: true);

    public void Clean(GodotProject project)
    {
        if (toolChain.Clean(project))
        {
            ExtensionManifest.Clean(project, Target);
        }
        Console.WriteLine($"Cleaned {Target.Key} {Target.Type} {Target.Configuration}.");
    }

    internal void BuildCore(GodotProject project, bool rebuild, Action<NativeBuildPlan, BuildToolChain.Preparation?>? export = null)
    {
        var managed = ExtensionManifest.DeploymentLibraries(project, libraries);
        ExtensionManifest.CheckDestinations(managed);
        var plan = CreatePlan(project, Target);
        var conflicts = ExtensionManifest.FindLayoutConflicts(project, managed, plan);
        BuildToolChain.Preparation? prepared = null;
        if (plan.Products.Count > 0)
        {
            var sdk = GodotCppSDK.Resolve(project, validate: true);
            prepared = toolChain.Prepare(project, plan, sdk, generateBindings: false);
        }
        int prebuilt = PrebuiltAddonValidator.Validate(project, managed, Target, prepared?.SdkSettings);
        if (rebuild)
        {
            toolChain.Clean(project);
        }
        if (prepared != null)
        {
            toolChain.Build(project, prepared);
        }
        else
        {
            Console.WriteLine(prebuilt == 0
                ? "No native modules found."
                : $"Prebuilt extensions ready: {prebuilt} ({Target.Feature}).");
        }
        ExtensionManifest.Deploy(project, plan, conflicts, prepared,
            export == null ? null : () => export(plan, prepared));
    }

    private NativeBuildPlan CreatePlan(GodotProject project, BuildTarget target)
    {
        var plan = NativeBuildPlan.Create(rules, libraries, target);
        if (plan.Products.Count != 0)
        {
            RegistrationGenerator.Generate(project, plan);
        }
        return plan;
    }
}
