using System.Text.Json;

namespace AZGodotBuildTool;

internal static class VisualStudioCodeCompilationDatabase
{
    public static string Serialize(IReadOnlyList<NativeLibrary> libraries, IdeBuildSettings model)
    {
        // Use only the declaring library's standalone view. A shared source may also be
        // compiled by other products, each with a different export definition.
        var files = new Dictionary<string, CompileUnit>(BuildHostPlatform.Current.PathComparer);
        foreach (var library in libraries)
        {
            if (!model.Projects.TryGetValue(library, out var project))
            {
                throw new InvalidOperationException($"Missing {model.Target.Feature} project settings for '{library.Name}'.");
            }
            Add(project.ProductUnit);
            foreach (var module in library.Modules)
            {
                if (!project.Modules.TryGetValue(module, out var settings))
                {
                    throw new InvalidOperationException($"Missing {model.Target.Feature} module settings for '{module.Name}'.");
                }
                // Includes generated classes.cpp. Header-only modules have no command to publish.
                foreach (var unit in settings.Units.Values)
                {
                    Add(unit);
                }
            }
        }

        var entries = files.Values.OrderBy(unit => unit.SourceFile, StringComparer.Ordinal).Select(unit => new
        {
            directory = unit.WorkingDirectory,
            file = unit.SourceFile,
            arguments = unit.Arguments
        });
        return JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine;

        void Add(CompileUnit unit)
        {
            if (unit.Target != model.Target || string.IsNullOrWhiteSpace(unit.WorkingDirectory) ||
                string.IsNullOrWhiteSpace(unit.SourceFile) || unit.Arguments.Count == 0 ||
                string.IsNullOrWhiteSpace(unit.Arguments[0]))
            {
                throw new InvalidOperationException($"Incomplete {model.Target.Feature} compilation data for '{unit.SourceFile}'.");
            }
            if (!files.TryAdd(unit.SourceFile, unit))
            {
                throw new InvalidOperationException($"Duplicate {model.Target.Feature} compilation data for '{unit.SourceFile}'.");
            }
        }
    }
}
