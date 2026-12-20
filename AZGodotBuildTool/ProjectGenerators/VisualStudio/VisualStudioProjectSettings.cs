namespace AZGodotBuildTool;

internal sealed record VisualStudioProjectSettings(
    string? PlatformToolset,
    string? WindowsTargetPlatformVersion,
    string BuildCommand,
    string RebuildCommand,
    string CleanCommand,
    IReadOnlyList<string> IncludeDirectories,
    IReadOnlyList<string> Definitions,
    IReadOnlyList<string> CompileOptions)
{
    public static VisualStudioProjectSettings Create(string config, BuildToolCommand tool, IdeProjectSettings? project)
    {
        string invocation = string.Join(' ', tool.Arguments.Prepend(tool.Executable).Select(path => $"\"{path}\""));
        string Command(string action) => $"{invocation} {action} --config {config.ToLowerInvariant()}";

        if (project is null)
        {
            return new(null, null, Command("build"), Command("rebuild"), Command("clean"), [], [], []);
        }

        var entry = project.ProductUnit;
        var (toolset, sdk) = VisualStudioPlatformAdapter.Toolset(entry.Environment);
        var includes = entry.IncludeDirectories.Concat(entry.SystemIncludeDirectories).ToArray();
        var definitions = entry.Definitions.ToHashSet(StringComparer.Ordinal);

        // OBJECT targets can have a different set of implicit macros from the final library.
        // Lift only shared definitions and a common include suffix to the project level.
        int shared = includes.Length;
        void Intersect(IReadOnlyList<string> normal, IReadOnlyList<string> system, IReadOnlyList<string> macros)
        {
            definitions.IntersectWith(macros);
            var paths = normal.Concat(system).ToArray();
            int limit = Math.Min(shared, paths.Length);
            shared = 0;
            while (shared < limit && includes[^(shared + 1)] == paths[^(shared + 1)])
            {
                shared++;
            }
        }
        foreach (var module in project.Modules.Values)
        {
            Intersect(module.IncludeDirectories, module.SystemIncludeDirectories, module.Definitions);
            foreach (var unit in module.Units.Values)
            {
                Intersect(unit.IncludeDirectories, unit.SystemIncludeDirectories, unit.Definitions);
            }
        }

        return new(toolset, sdk, Command("build"), Command("rebuild"), Command("clean"),
            includes[^shared..], [.. entry.Definitions.Where(definitions.Contains)], entry.CompileOptions);
    }
}
