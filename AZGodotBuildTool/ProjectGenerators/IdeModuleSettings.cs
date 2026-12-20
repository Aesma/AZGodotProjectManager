namespace AZGodotBuildTool;

internal sealed record IdeModuleSettings(
    IReadOnlyDictionary<string, CompileUnit> Units,
    IReadOnlyList<string> IncludeDirectories,
    IReadOnlyList<string> SystemIncludeDirectories,
    IReadOnlyList<string> Definitions,
    IReadOnlyList<string> CompileOptions)
{
    public bool IsRuleDerived => Units.Count == 0;

    public static IdeModuleSettings Create(NativeBuildPlan plan, CompileUnit project, NativeModule module,
        IEnumerable<CompileUnit> units)
    {
        var byFile = units.ToDictionary(unit => unit.SourceFile, BuildHostPlatform.Current.PathComparer).AsReadOnly();
        foreach (var file in module.Sources)
        {
            if (!byFile.ContainsKey(file))
            {
                throw new InvalidOperationException(
                    $"Missing compile unit for '{file}' in {project.Product.TargetName} ({plan.Target.Feature}).");
            }
        }

        // Use a module source as the header context, or its generated registration
        // if that is the module's only translation unit. Source files keep their own units.
        if (byFile.Count > 0)
        {
            var context = module.Sources.Count > 0 ? byFile[module.Sources[0]] : byFile.Values.First();
            return new IdeModuleSettings(byFile, context.IncludeDirectories, context.SystemIncludeDirectories,
                context.Definitions, context.CompileOptions);
        }

        // Header-only modules have no compiler invocation. Overlay their rule data
        // on the product settings and use the toolchain's actual language switch.
        var rules = plan.GetCompileEnvironment(project.Product, module);
        var current = project.Environment.StandardOption(project.CppStandard);
        var requested = project.Environment.StandardOption(rules.CppStandard);
        return new IdeModuleSettings(byFile,
            [.. rules.IncludeDirectories, .. project.IncludeDirectories],
            project.SystemIncludeDirectories,
            [.. project.Definitions, .. rules.Definitions],
            [.. project.CompileOptions.Where(option => option != current), requested]);
    }
}
