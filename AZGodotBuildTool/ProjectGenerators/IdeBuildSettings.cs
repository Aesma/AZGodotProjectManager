namespace AZGodotBuildTool;

internal sealed record IdeBuildSettings(
    BuildTarget Target,
    ToolChainEnvironment Environment,
    IReadOnlyDictionary<NativeLibrary, IdeProjectSettings> Projects)
{
    public static IdeBuildSettings Create(NativeBuildPlan plan, CompilationModel model)
    {
        if (plan.Target != model.Target)
        {
            throw new InvalidOperationException($"Compilation model does not match {plan.Target.Feature}.");
        }

        // Project files represent independent libraries. In particular, a shared module
        // must use the exporting target of its own library, not a merged deployment.
        var products = model.Units.ToLookup(unit => unit.Product);
        var projects = new Dictionary<NativeLibrary, IdeProjectSettings>();
        foreach (var (library, product) in plan.StandaloneProducts)
        {
            var units = products[product].ToLookup(unit => unit.Module);
            var project = units[null].SingleOrDefault()
                ?? throw new InvalidOperationException($"Missing product settings for {product.TargetName} ({model.Target.Feature}).");
            var modules = library.Modules.Where(plan.IsActive).ToDictionary(module => module,
                module => IdeModuleSettings.Create(plan, project, module, units[module]));
            projects.Add(library, new IdeProjectSettings(project, modules.AsReadOnly()));
        }
        return new IdeBuildSettings(model.Target, model.Environment, projects.AsReadOnly());
    }
}
