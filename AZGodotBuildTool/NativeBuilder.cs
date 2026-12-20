namespace AZGodotBuildTool;

internal sealed class NativeBuilder
{
    private readonly BuildToolChain toolChain;
    private readonly List<NativeLibrary> libraries;
    private readonly bool exportBackend;
    private readonly List<ProjectGenerator> generators = [];
    private BuildTarget Target => toolChain.Target;

    public NativeBuilder(BuildToolChain toolChain, IReadOnlySet<ProjectFileFormat> formats, List<NativeLibrary> libraries)
    {
        this.toolChain = toolChain;
        this.libraries = libraries;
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
        var sdk = GodotCppSDK.Resolve(project, validate: !Target.ExportOnly && libraries.Count > 0 &&
            (requested.Length != 0 || exportBackend));
        ExtensionManifest.CheckDestinations(libraries);

        var settings = new Dictionary<string, IdeBuildSettings>();

        // Backend export and project generators share a single preparation per configuration.
        foreach (var config in configurations)
        {
            var variant = Target with { Configuration = config };
            var chain = variant == Target ? toolChain : BuildPlatform.Get(variant.Platform).CreateToolChain(variant);
            var plan = CreatePlan(project, libraries, variant);
            bool requireModel = requested.Contains(config, StringComparer.Ordinal);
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
                if (Target.ExportOnly && libraries.Count > 0)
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
            generator.Generate(project, Target, libraries, selected);
        }
        if (libraries.Count == 0)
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
        Console.WriteLine($"Cleaned {Target.Key} {Target.Configuration}.");
    }

    private void BuildCore(GodotProject project, bool rebuild)
    {
        if (libraries.Count == 0)
        {
            int prebuilt = PrebuiltAddonValidator.Validate(project, libraries, Target);
            if (rebuild)
            {
                Clean(project);
            }
            Console.WriteLine(prebuilt == 0
                ? "No native modules found."
                : $"Prebuilt extensions ready: {prebuilt} ({Target.Feature}).");
            return;
        }

        var sdk = GodotCppSDK.Resolve(project, validate: true);
        ExtensionManifest.CheckDestinations(libraries);
        var plan = CreatePlan(project, libraries, Target);
        var conflicts = ExtensionManifest.FindLayoutConflicts(project, libraries, plan);
        var prepared = toolChain.Prepare(project, plan, sdk, generateBindings: false);
        PrebuiltAddonValidator.Validate(project, libraries, Target, prepared.SdkSettings);
        if (rebuild)
        {
            toolChain.Clean(project);
        }
        toolChain.Build(project, prepared);
        ExtensionManifest.Deploy(project, plan, conflicts, prepared);
    }

    private static NativeBuildPlan CreatePlan(GodotProject project, List<NativeLibrary> libraries, BuildTarget target)
    {
        var plan = NativeBuildPlan.Create(project, libraries, target);
        if (libraries.Count != 0)
        {
            RegistrationGenerator.Generate(project, libraries, plan);
        }
        return plan;
    }
}
